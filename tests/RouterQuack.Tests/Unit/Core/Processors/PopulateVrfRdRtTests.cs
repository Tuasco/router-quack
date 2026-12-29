using Microsoft.Extensions.Logging;
using NSubstitute;
using RouterQuack.Core.Processors;
using RouterQuack.Tests.Unit.TestHelpers;

namespace RouterQuack.Tests.Unit.Core.Processors;

public class PopulateVrfRdRtTests
{
    private readonly ILogger<PopulateVrfRdRt> _logger = Substitute.For<ILogger<PopulateVrfRdRt>>();

    private static Vrf CreateVrf(string name, string? rd = null,
        ICollection<string>? importTargets = null,
        ICollection<string>? exportTargets = null) => new()
    {
        Name = name,
        RouteDistinguisher = rd,
        ImportTargets = importTargets,
        ExportTargets = exportTargets
    };

    [Test]
    public async Task Process_VrfWithoutRdRt_GeneratesFromAsnAndIndex()
    {
        var vrf = CreateVrf("CUSTOMER_A");
        var int1 = TestData.CreateInterface(vrf: "CUSTOMER_A");
        var int2 = TestData.CreateInterface();
        TestData.LinkInterfaces(int1, int2);
        var router = TestData.CreateRouter(vrfs: [vrf], interfaces: [int1, int2]);
        var asses = new List<As> { TestData.CreateAs(number: 111, routers: [router]) };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        await Assert.That(vrf.RouteDistinguisher).IsEqualTo("111:1");
        await Assert.That(vrf.ImportTargets).Contains("111:100");
        await Assert.That(vrf.ExportTargets).Contains("111:100");
    }

    [Test]
    public async Task Process_VrfWithRdAlreadySet_KeepsExistingRd()
    {
        var vrf = CreateVrf("CUSTOMER_A", rd: "999:42");
        var router = TestData.CreateRouter(vrfs: [vrf]);
        var asses = new List<As> { TestData.CreateAs(number: 111, routers: [router]) };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        await Assert.That(vrf.RouteDistinguisher).IsEqualTo("999:42");
    }

    [Test]
    public async Task Process_VrfWithRtAlreadySet_KeepsExistingRt()
    {
        var vrf = CreateVrf("CUSTOMER_A",
            importTargets: ["999:42"],
            exportTargets: ["999:42"]);
        var router = TestData.CreateRouter(vrfs: [vrf]);
        var asses = new List<As> { TestData.CreateAs(number: 111, routers: [router]) };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        await Assert.That(vrf.ImportTargets).Contains("999:42");
        await Assert.That(vrf.ExportTargets).Contains("999:42");
    }

    [Test]
    public async Task Process_TwoVrfs_GetDifferentIndices()
    {
        var vrfA = CreateVrf("CUSTOMER_A");
        var vrfB = CreateVrf("CUSTOMER_B");
        var int1 = TestData.CreateInterface(vrf: "CUSTOMER_A");
        var int2 = TestData.CreateInterface(vrf: "CUSTOMER_B");
        TestData.LinkInterfaces(int1, int2);
        var router = TestData.CreateRouter(vrfs: [vrfA, vrfB], interfaces: [int1, int2]);
        var asses = new List<As> { TestData.CreateAs(number: 111, routers: [router]) };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        await Assert.That(vrfA.RouteDistinguisher).IsEqualTo("111:1");
        await Assert.That(vrfB.RouteDistinguisher).IsEqualTo("111:2");
        await Assert.That(vrfA.ImportTargets).Contains("111:100");
        await Assert.That(vrfB.ImportTargets).Contains("111:200");
    }

    [Test]
    public async Task Process_SameVrfNameAcrossRouters_GetsDifferentRds()
    {
        var vrf1 = CreateVrf("CUSTOMER_A");
        var vrf2 = CreateVrf("CUSTOMER_A");
        var int1 = TestData.CreateInterface(vrf: "CUSTOMER_A");
        var int2 = TestData.CreateInterface(vrf: "CUSTOMER_A");
        TestData.LinkInterfaces(int1, int2);
        var r1 = TestData.CreateRouter(name: "R1", vrfs: [vrf1], interfaces: [int1]);
        var r2 = TestData.CreateRouter(name: "R2", vrfs: [vrf2], interfaces: [int2]);
        var asses = new List<As> { TestData.CreateAs(number: 111, routers: [r1, r2]) };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        // Each VRF instance gets a unique RD
        await Assert.That(vrf1.RouteDistinguisher).IsEqualTo("111:1");
        await Assert.That(vrf2.RouteDistinguisher).IsEqualTo("111:2");
    }

    [Test]
    public async Task Process_SameVrfNameAcrossRouters_GetsSameRt()
    {
        var vrf1 = CreateVrf("CUSTOMER_A");
        var vrf2 = CreateVrf("CUSTOMER_A");
        var int1 = TestData.CreateInterface(vrf: "CUSTOMER_A");
        var int2 = TestData.CreateInterface(vrf: "CUSTOMER_A");
        TestData.LinkInterfaces(int1, int2);
        var r1 = TestData.CreateRouter(name: "R1", vrfs: [vrf1], interfaces: [int1]);
        var r2 = TestData.CreateRouter(name: "R2", vrfs: [vrf2], interfaces: [int2]);
        var asses = new List<As> { TestData.CreateAs(number: 111, routers: [r1, r2]) };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        // Same VRF name → same RT index → same RT on both routers
        await Assert.That(vrf1.ImportTargets).Contains("111:100");
        await Assert.That(vrf2.ImportTargets).Contains("111:100");
    }

    [Test]
    public async Task Process_DifferentCustomerAsns_EachStartsRtIndexAt100()
    {
        var peVrfA = CreateVrf("CUSTOMER_A");
        var peVrfB = CreateVrf("CUSTOMER_B");

        var peIntA = TestData.CreateInterface(name: "GigabitEthernet3/0", bgp: BgpRelationship.Client, vrf: "CUSTOMER_A");
        var ceIntA = TestData.CreateInterface(name: "GigabitEthernet1/0", bgp: BgpRelationship.Provider);
        TestData.LinkInterfaces(peIntA, ceIntA);

        var peIntB = TestData.CreateInterface(name: "GigabitEthernet2/0", bgp: BgpRelationship.Client, vrf: "CUSTOMER_B");
        var ceIntB = TestData.CreateInterface(name: "GigabitEthernet1/0", bgp: BgpRelationship.Provider);
        TestData.LinkInterfaces(peIntB, ceIntB);

        var pe = TestData.CreateRouter(name: "PE", vrfs: [peVrfA, peVrfB], interfaces: [peIntA, peIntB]);
        var ceA = TestData.CreateRouter(name: "CE-A", interfaces: [ceIntA]);
        var ceB = TestData.CreateRouter(name: "CE-B", interfaces: [ceIntB]);

        var asses = new List<As>
        {
            TestData.CreateAs(number: 111, routers: [pe]),
            TestData.CreateAs(number: 200, routers: [ceA]),
            TestData.CreateAs(number: 300, routers: [ceB])
        };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        await Assert.That(peVrfA.RouteDistinguisher).IsEqualTo("200:1");
        await Assert.That(peVrfB.RouteDistinguisher).IsEqualTo("300:1");
        await Assert.That(peVrfA.ImportTargets).Contains("200:100");
        await Assert.That(peVrfA.ExportTargets).Contains("200:100");
        await Assert.That(peVrfB.ImportTargets).Contains("300:100");
        await Assert.That(peVrfB.ExportTargets).Contains("300:100");
    }

    [Test]
    public async Task Process_DifferentCustomerAsnsAcrossTwoPes_GeneratesConsistentRtsAndUniqueRds()
    {
        var pe1VrfA = CreateVrf("CUSTOMER_A");
        var pe1VrfB = CreateVrf("CUSTOMER_B");
        var pe2VrfA = CreateVrf("CUSTOMER_A");
        var pe2VrfB = CreateVrf("CUSTOMER_B");

        var pe1IntA = TestData.CreateInterface(vrf: "CUSTOMER_A");
        var ceA1Int = TestData.CreateInterface();
        TestData.LinkInterfaces(pe1IntA, ceA1Int);

        var pe1IntB = TestData.CreateInterface(vrf: "CUSTOMER_B");
        var ceB1Int = TestData.CreateInterface();
        TestData.LinkInterfaces(pe1IntB, ceB1Int);

        var pe2IntA = TestData.CreateInterface(vrf: "CUSTOMER_A");
        var ceA2Int = TestData.CreateInterface();
        TestData.LinkInterfaces(pe2IntA, ceA2Int);

        var pe2IntB = TestData.CreateInterface(vrf: "CUSTOMER_B");
        var ceB2Int = TestData.CreateInterface();
        TestData.LinkInterfaces(pe2IntB, ceB2Int);

        var pe1 = TestData.CreateRouter(name: "PE1", vrfs: [pe1VrfA, pe1VrfB], interfaces: [pe1IntA, pe1IntB]);
        var pe2 = TestData.CreateRouter(name: "PE2", vrfs: [pe2VrfA, pe2VrfB], interfaces: [pe2IntA, pe2IntB]);
        var ceA1 = TestData.CreateRouter(name: "CE-A1", interfaces: [ceA1Int]);
        var ceA2 = TestData.CreateRouter(name: "CE-A2", interfaces: [ceA2Int]);
        var ceB1 = TestData.CreateRouter(name: "CE-B1", interfaces: [ceB1Int]);
        var ceB2 = TestData.CreateRouter(name: "CE-B2", interfaces: [ceB2Int]);

        var asses = new List<As>
        {
            TestData.CreateAs(number: 111, routers: [pe1, pe2]),
            TestData.CreateAs(number: 200, routers: [ceA1, ceA2]),
            TestData.CreateAs(number: 300, routers: [ceB1, ceB2])
        };

        var context = ContextFactory.Create(asses: asses);
        new PopulateVrfRdRt(_logger, context).Process();

        await Assert.That(pe1VrfA.RouteDistinguisher).IsEqualTo("200:1");
        await Assert.That(pe2VrfA.RouteDistinguisher).IsEqualTo("200:2");
        await Assert.That(pe1VrfB.RouteDistinguisher).IsEqualTo("300:1");
        await Assert.That(pe2VrfB.RouteDistinguisher).IsEqualTo("300:2");

        await Assert.That(pe1VrfA.ImportTargets).Contains("200:100");
        await Assert.That(pe2VrfA.ImportTargets).Contains("200:100");
        await Assert.That(pe1VrfB.ImportTargets).Contains("300:100");
        await Assert.That(pe2VrfB.ImportTargets).Contains("300:100");
    }

    [Test]
    public async Task Process_RouterWithNoVrfs_DoesNotThrow()
    {
        var router = TestData.CreateRouter(vrfs: []);
        var asses = new List<As> { TestData.CreateAs(routers: [router]) };

        var context = ContextFactory.Create(asses: asses);

        await Assert.That(Act).ThrowsNothing();
        return;

        void Act() => new PopulateVrfRdRt(_logger, context).Process();
    }
}