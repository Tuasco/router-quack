using System.Net;
using Microsoft.Extensions.Logging;
using NSubstitute;
using RouterQuack.IO.Cisco;
using RouterQuack.Tests.Unit.TestHelpers;

namespace RouterQuack.Tests.Unit.IO.Cisco;

public class CiscoWriterHostnameTests
{
    private readonly ILogger<CiscoWriter> _logger = Substitute.For<ILogger<CiscoWriter>>();

    [Test]
    public async Task WriteFiles_RouterWithCustomHostname_EmitsCustomHostnameAndKeepsRouterNameFile()
    {
        var outputDirectory = Path.Combine(Path.GetTempPath(), $"router-quack-hostname-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);

        try
        {
            var router = TestData.CreateRouter(
                name: "R1",
                hostname: "pe1-core.example",
                id: IPAddress.Parse("1.1.1.1"),
                useDefaultId: false);
            var localAs = TestData.CreateAs(number: 100, routers: [router]);
            var context = ContextFactory.Create(asses: [localAs]);
            var writer = new CiscoWriter(_logger, context);

            writer.WriteFiles(outputDirectory);

            var configPath = Path.Combine(outputDirectory, "100", "R1.cfg");
            await Assert.That(File.Exists(configPath)).IsTrue();
            var config = await File.ReadAllTextAsync(configPath);
            await Assert.That(config).Contains("hostname pe1-core.example");
            await Assert.That(config).DoesNotContain("hostname R1");
        }
        finally
        {
            if (Directory.Exists(outputDirectory))
                Directory.Delete(outputDirectory, true);
        }
    }

    [Test]
    public async Task WriteFiles_RouterWithoutCustomHostname_FallsBackToRouterName()
    {
        var outputDirectory = Path.Combine(Path.GetTempPath(), $"router-quack-hostname-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);

        try
        {
            var router = TestData.CreateRouter(
                name: "R1",
                id: IPAddress.Parse("1.1.1.1"),
                useDefaultId: false);
            var localAs = TestData.CreateAs(number: 100, routers: [router]);
            var context = ContextFactory.Create(asses: [localAs]);
            var writer = new CiscoWriter(_logger, context);

            writer.WriteFiles(outputDirectory);

            var configPath = Path.Combine(outputDirectory, "100", "R1.cfg");
            var config = await File.ReadAllTextAsync(configPath);
            await Assert.That(config).Contains("hostname R1");
        }
        finally
        {
            if (Directory.Exists(outputDirectory))
                Directory.Delete(outputDirectory, true);
        }
    }
}
