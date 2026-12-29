using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using NSubstitute;
using RouterQuack.IO.Gns3;
using RouterQuack.IO.Gns3.Utils;
using RouterQuack.Tests.Unit.TestHelpers;
using Context = RouterQuack.Core.Models.Context;

namespace RouterQuack.Tests.Unit.IO.Gns3;

public class Gns3DeployerTests
{
    private readonly ILogger<Gns3Deployer> _logger = Substitute.For<ILogger<Gns3Deployer>>();

    [Test]
    public async Task DeployConfigs_ProjectNameNotFound_LogsActionableErrorWithoutThrowing()
    {
        // Arrange
        using var apiClient = CreateClient(request =>
        {
            if (request.RequestUri?.AbsolutePath == "/v2/projects")
            {
                return JsonResponse(
                    HttpStatusCode.OK,
                    """[{"project_id":"p1","name":"isp-lab","status":"opened"}]""");
            }

            return JsonResponse(HttpStatusCode.NotFound, """{"message":"Not found","status":404}""");
        });

        var context = CreateDeployContext("wrong-project-name");
        var deployer = new Gns3Deployer(apiClient, _logger, context);

        // Act
        deployer.DeployConfigs(Path.GetTempPath());

        // Assert
        await Assert.That(context.ErrorsOccurred).IsTrue();
    }

    [Test]
    public async Task DeployConfigs_NodesEndpointReturnsErrorObjectWithoutStatus_LogsErrorInsteadOfJsonException()
    {
        // Arrange
        using var apiClient = CreateClient(request =>
        {
            if (request.RequestUri?.AbsolutePath == "/v2/projects")
            {
                return JsonResponse(
                    HttpStatusCode.OK,
                    """[{"project_id":"p1","name":"my-lab","status":"closed"}]""");
            }

            if (request.RequestUri?.AbsolutePath == "/v2/projects/p1/nodes")
            {
                return JsonResponse(
                    HttpStatusCode.Forbidden,
                    """{"message":"Project 'my-lab' is not opened"}""");
            }

            return JsonResponse(HttpStatusCode.NotFound, "{}");
        });

        var context = CreateDeployContext("my-lab");
        var deployer = new Gns3Deployer(apiClient, _logger, context);

        // Act
        deployer.DeployConfigs(Path.GetTempPath());

        // Assert
        await Assert.That(context.ErrorsOccurred).IsTrue();
        await Assert.That(apiClient.LastStatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task DeployConfigs_NodesResponseIncludesNodeMissingOptionalStatus_DeserializesAndDeploysCleanly()
    {
        // Arrange
        var tempDir = Path.Combine(Path.GetTempPath(), $"router-quack-gns3-{Guid.NewGuid():N}");
        var asDir = Path.Combine(tempDir, "100");
        Directory.CreateDirectory(asDir);
        await File.WriteAllTextAsync(Path.Combine(asDir, "R1.cfg"), "hostname R1\nend");

        try
        {
            var uploadedFiles = new List<string>();
            using var apiClient = CreateClient(request =>
            {
                var path = request.RequestUri?.AbsolutePath;
                if (path == "/v2/projects")
                {
                    return JsonResponse(
                        HttpStatusCode.OK,
                        """[{"project_id":"p1","name":"my-lab"}]""");
                }

                if (path == "/v2/projects/p1/nodes" && request.Method == HttpMethod.Get)
                {
                    // First node omits optional "status" and "node_type" properties
                    return JsonResponse(
                        HttpStatusCode.OK,
                        """
                        [
                          {"node_id":"sw1","name":"Switch1"},
                          {"node_id":"n1","name":"R1","node_type":"dynamips","status":"stopped"}
                        ]
                        """);
                }

                if (path == "/v2/projects/p1/nodes/n1" && request.Method == HttpMethod.Get)
                {
                    return JsonResponse(
                        HttpStatusCode.OK,
                        """{"node_id":"n1","name":"R1","node_type":"dynamips","properties":{"dynamips_id":1}}""");
                }

                if (path == "/v2/projects/p1/nodes/n1/files/configs/i1_startup-config.cfg"
                    && request.Method == HttpMethod.Post)
                {
                    uploadedFiles.Add(path);
                    return JsonResponse(HttpStatusCode.Created, "{}");
                }

                return JsonResponse(HttpStatusCode.NotFound, "{}");
            });

            var context = CreateDeployContext("my-lab");
            var deployer = new Gns3Deployer(apiClient, _logger, context);

            // Act
            deployer.DeployConfigs(tempDir);

            // Assert
            await Assert.That(context.ErrorsOccurred).IsFalse();
            await Assert.That(uploadedFiles).Count().IsEqualTo(1);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Test]
    public async Task DeployConfigs_ProjectsEndpointReturnsMalformedJson_LogsErrorWithoutUnhandledJsonException()
    {
        // Arrange
        using var apiClient = CreateClient(_ =>
            JsonResponse(HttpStatusCode.OK, """{"unexpected":"object"}"""));

        var context = CreateDeployContext("my-lab");
        var deployer = new Gns3Deployer(apiClient, _logger, context);

        // Act
        deployer.DeployConfigs(Path.GetTempPath());

        // Assert
        await Assert.That(context.ErrorsOccurred).IsTrue();
        await Assert.That(apiClient.LastError).IsNotNull();
    }

    private static Context CreateDeployContext(string projectName)
    {
        var router = TestData.CreateRouter(name: "R1");
        var @as = new As
        {
            Number = 100,
            Igp = IgpType.OSPF,
            Core = CoreType.None,
            AddressFamily = IpVersion.IPv4,
            Routers = [router],
            Deploy = new DeployInfo
            {
                Gns3 = new Gns3Info
                {
                    Server = new Uri("http://localhost:3080"),
                    Project = projectName
                }
            }
        };

        return ContextFactory.Create(asses: [@as]);
    }

    private static Gns3ApiClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var handler = new StubHttpMessageHandler(responder);
        return new Gns3ApiClient(new HttpClient(handler));
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
