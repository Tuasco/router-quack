namespace RouterQuack.Core.Processors;

/// <summary>
/// Auto-generates RD and RT for VRFs that don't have them explicitly configured.
/// RD format: {ceASN}:{rdCounter}, RT format: {ceASN}:{ceVrfIndex * 100}
/// </summary>
public class PopulateVrfRdRt(ILogger<PopulateVrfRdRt> logger, Context context) : IProcessor
{
    public string BeginMessage => "Populating VRF route distinguishers and route targets";
    public ILogger Logger { get; } = logger;
    public Context Context { get; } = context;

    public void Process()
    {
        foreach (var @as in Context.Asses)
        {
            // Collect all unique VRF names per CE ASN across all routers in this AS
            var vrfIndexByCeAsnAndName = @as.Routers
                .SelectMany(router => router.Vrfs
                    .Select(vrf => (
                        vrf.Name,
                        Interface: router.Interfaces.FirstOrDefault(i => i.Vrf == vrf.Name)))
                    .Where(x => x.Interface is not null)
                    .Select(x => (CeAsn: x.Interface!.Neighbour!.AsNumber, x.Name)))
                .GroupBy(x => x.CeAsn)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.Name)
                        .Distinct()
                        .OrderBy(n => n, StringComparer.Ordinal)
                        .Select((name, i) => (name, index: i + 1))
                        .ToDictionary(x => x.name, x => x.index, StringComparer.Ordinal));

            // One counter per CE ASN, each starting at 1
            var rdCounterByCeAsn = new Dictionary<int, int>();

            foreach (var router in @as.Routers)
            {
                foreach (var vrf in router.Vrfs.ToList())
                {
                    var @interface = router.Interfaces.FirstOrDefault(i => i.Vrf == vrf.Name);

                    if (@interface is null)
                    {
                        router.Vrfs.Remove(vrf);
                        continue;
                    }

                    var ceAsNumber = @interface.Neighbour!.AsNumber;
                    var rtIndex = vrfIndexByCeAsnAndName[ceAsNumber][vrf.Name];

                    if (string.IsNullOrEmpty(vrf.RouteDistinguisher))
                    {
                        var counter = rdCounterByCeAsn.GetValueOrDefault(ceAsNumber, 0);
                        rdCounterByCeAsn[ceAsNumber] = ++counter;

                        vrf.RouteDistinguisher = $"{ceAsNumber}:{counter}";
                    }

                    if (vrf.ImportTargets is null or { Count: 0 })
                        vrf.ImportTargets = [$"{ceAsNumber}:{rtIndex * 100}"];

                    if (vrf.ExportTargets is null or { Count: 0 })
                        vrf.ExportTargets = [$"{ceAsNumber}:{rtIndex * 100}"];
                }
            }
        }
    }
}