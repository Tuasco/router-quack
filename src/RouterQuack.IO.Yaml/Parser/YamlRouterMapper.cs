using JetBrains.Annotations;
using Microsoft.Extensions.Logging;
using RouterQuack.IO.Yaml.Extensions;

namespace RouterQuack.IO.Yaml.Parser;

/// <summary>
/// Maps <see cref="YamlRouter"/> definitions to core <see cref="Router"/> models.
/// </summary>
public class YamlRouterMapper(ILogger<YamlRouterMapper> logger, YamlInterfaceMapper yamlInterfaceMapper)
{
    /// <summary>
    /// Convert <see cref="YamlRouter"/> definitions of an AS into core router models.
    /// </summary>
    /// <param name="yamlAs"><see cref="YamlAs"/> containing default values.</param>
    /// <param name="parentAs"><see cref="As"/> definitions that owns the mapped routers.</param>
    /// <param name="context">Using execution context.</param>
    /// <returns>The mapped routers.</returns>
    public ICollection<Router> Map(YamlAs yamlAs,
        As parentAs,
        Context context)
    {
        ICollection<Router> routers = [];

        foreach (var (key, value) in yamlAs.Routers)
        {
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            // When only the key is declared (no YAML body), value will be null.
            if (value is null)
            {
                LogError(context, "Router {RouterName} in AS number {AsNumber}: Body cannot be empty.",
                    key, parentAs.Number);
                continue;
            }

            if (value.Hostname is not null && string.IsNullOrWhiteSpace(value.Hostname))
            {
                LogError(context, "Router {RouterName} in AS number {AsNumber}: Hostname cannot be empty or whitespace.",
                    key, parentAs.Number);
            }

            var router = new Router
            {
                Name = key,
                Hostname = string.IsNullOrWhiteSpace(value.Hostname) ? null : value.Hostname,
                Id = value.Id,
                Brand = value.Brand ?? yamlAs.Brand,
                LoopbackAddressV4 = value.LoopbackV4,
                LoopbackAddressV6 = value.LoopbackV6,
                Bgp = value.Bgp,
                AdditionalConfig = value.AdditionalConfig,
                Interfaces = [],
                ParentAs = parentAs,
                External = value.External ?? yamlAs.External,
                Vrfs = new(value.Vrfs.ToEnumerable()
                    .Concat(yamlAs.Vrfs.ToEnumerable().Select(CloneVrf))
                    .DistinctBy(v => v.Name))
            };

            value.Mtu ??= yamlAs.Mtu;

            router.Interfaces = yamlInterfaceMapper.Map(value, router, context);
            routers.Add(router);
        }

        return routers;
    }

    private static Vrf CloneVrf(Vrf source) => new()
    {
        Name = source.Name,
        RouteDistinguisher = null,
        OverrideAs = source.OverrideAs,
        ImportTargets = source.ImportTargets?.ToList(),
        ExportTargets = source.ExportTargets?.ToList()
    };

    private void LogError(Context context, [StructuredMessageTemplate] string message, params object?[] args)
    {
        logger.LogError(message, args);
        context.ApplyError();
    }
}