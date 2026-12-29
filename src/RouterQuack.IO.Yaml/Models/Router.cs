using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace RouterQuack.IO.Yaml.Models;

[SuppressMessage("ReSharper", "ClassNeverInstantiated.Global")]
[SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global")]
public sealed class Router
{
    public string? Hostname { get; init; }

    public IPAddress? Id { get; init; }

    public RouterBrand? Brand { get; init; }

    public IPAddress? LoopbackV4 { get; init; }

    public IPAddress? LoopbackV6 { get; init; }

    public int? Mtu { get; set; }

    public BgpConfig Bgp { get; init; } = new();

    public bool? External { get; init; }

    public string? AdditionalConfig { get; init; }

    public IDictionary<string, Vrf>? Vrfs { get; init; }

    public required IDictionary<string, YamlInterface> Interfaces { get; init; }
}