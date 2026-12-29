using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RouterQuack.IO.Gns3.Models;

namespace RouterQuack.IO.Gns3.Utils;

/// <summary>
/// Simplified HTTP client for communicating with GNS3 REST API.
/// </summary>
public sealed class Gns3ApiClient : IDisposable
{
    private readonly HttpClient _httpClient;

    /// <summary>
    /// Initialise a new <see cref="Gns3ApiClient"/> with default HTTP settings.
    /// </summary>
    public Gns3ApiClient() : this(new HttpClient { Timeout = TimeSpan.FromSeconds(30) })
    {
    }

    internal Gns3ApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    /// <summary>
    /// HTTP status code from the most recent failed API request, if one was received.
    /// </summary>
    public HttpStatusCode? LastStatusCode { get; private set; }

    /// <summary>
    /// Diagnostic description of the most recent failed API request, if any.
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Initialise the client with server URI.
    /// </summary>
    public void Initialize(Uri server)
    {
        if (_httpClient.BaseAddress != null && _httpClient.BaseAddress.Equals(server))
            return;

        _httpClient.BaseAddress = server;
    }

    /// <summary>
    /// Get all projects from the GNS3 server.
    /// </summary>
    public async Task<List<Gns3Project>?> GetProjectsAsync()
    {
        ResetErrorState();

        try
        {
            using var response = await _httpClient.GetAsync("/v2/projects");
            if (!response.IsSuccessStatusCode)
            {
                RecordHttpFailure(response);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<List<Gns3Project>>() ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            LastError = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Get a project by name.
    /// </summary>
    public async Task<Gns3Project?> GetProjectByNameAsync(string projectName)
    {
        var projects = await GetProjectsAsync();
        return projects?.FirstOrDefault(p => p.Name.Equals(projectName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Get all nodes in a project.
    /// </summary>
    public async Task<List<Gns3Node>?> GetProjectNodesAsync(string projectId)
    {
        ResetErrorState();

        try
        {
            using var response = await _httpClient.GetAsync($"/v2/projects/{projectId}/nodes");
            if (!response.IsSuccessStatusCode)
            {
                RecordHttpFailure(response);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<List<Gns3Node>>() ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            LastError = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Start, stop or reload a node.
    /// </summary>
    public async Task<bool> ControlNodeAsync(string projectId, string nodeId, NodeOperation operation)
    {
        ResetErrorState();
        var action = operation.ToString().ToLowerInvariant();

        try
        {
            using var response = await _httpClient.PostAsync(
                $"/v2/projects/{projectId}/nodes/{nodeId}/{action}", null);
            if (!response.IsSuccessStatusCode)
            {
                RecordHttpFailure(response);
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            LastError = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Upload a configuration file to a node.
    /// For Cisco Dynamips routers, we try all detected adapter slots.
    /// </summary>
    public async Task<bool> UploadConfigFileAsync(string projectId, string nodeId, string configContent, Gns3Node node)
    {
        var detailedNode = await GetNodeAsync(projectId, nodeId);
        if (detailedNode is null)
            return false;

        string filePath;
        if (detailedNode is { NodeType: "dynamips", Properties: not null }
            && detailedNode.Properties.TryGetValue("dynamips_id", out var dynamipsIdObj)
            && dynamipsIdObj is JsonElement { ValueKind: JsonValueKind.Number } dynamipsElement
            && dynamipsElement.TryGetInt32(out var dynamipsId))
        {
            // dynamips_id is the global instance counter -> matches the i{n} prefix
            filePath = $"configs/i{dynamipsId}_startup-config.cfg";
        }
        else
            // Fallback for non-Dynamips nodes
            filePath = "configs/startup-config.cfg";

        ResetErrorState();

        try
        {
            using var response = await _httpClient.PostAsync(
                $"/v2/projects/{projectId}/nodes/{nodeId}/files/{filePath}",
                new StringContent(configContent, Encoding.UTF8, "application/octet-stream"));
            if (!response.IsSuccessStatusCode)
            {
                RecordHttpFailure(response);
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            LastError = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Get detailed information about a specific node.
    /// </summary>
    private async Task<Gns3Node?> GetNodeAsync(string projectId, string nodeId)
    {
        ResetErrorState();

        try
        {
            using var response = await _httpClient.GetAsync($"/v2/projects/{projectId}/nodes/{nodeId}");
            if (!response.IsSuccessStatusCode)
            {
                RecordHttpFailure(response);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<Gns3Node>();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            LastError = ex.Message;
            return null;
        }
    }

    private void ResetErrorState()
    {
        LastStatusCode = null;
        LastError = null;
    }

    private void RecordHttpFailure(HttpResponseMessage response)
    {
        LastStatusCode = response.StatusCode;
        LastError = string.IsNullOrWhiteSpace(response.ReasonPhrase)
            ? $"HTTP {(int)response.StatusCode}"
            : $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
    }

    public void Dispose() => _httpClient.Dispose();
}

public enum NodeOperation
{
    Start,
    Stop,
    Reload
}