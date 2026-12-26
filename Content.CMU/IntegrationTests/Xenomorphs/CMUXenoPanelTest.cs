using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Shared.CMU14.Expeditions;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.CMU14.Xenomorphs;

public sealed class CMUXenoPanelTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task DeployAndFortifyOnOrdinaryGrid()
    {
        var map = await Pair.CreateTestMap();
        AdminXenoPack? pack = null;
        var members = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -14; x <= 14; x++)
            for (var y = -14; y <= 14; y++)
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            var ai = Server.System<CMUXenoPackSystem>();
            Assert.That(ai.DeployPack(map.Grid, Vector2i.Zero, "Unknown", 2, ref pack), Is.Zero);
            Assert.That(ai.DeployPack(map.Grid, Vector2i.Zero, "Mixed", 31, ref pack), Is.Zero);
            Assert.That(pack, Is.Null);
            Assert.That(ai.DeployPack(map.Grid, Vector2i.Zero, "Mixed", 6, ref pack), Is.EqualTo(6));
            Assert.That(ai.DeployPack(map.Grid, Vector2i.Zero, "Builders", 2, ref pack, 6), Is.EqualTo(2));
            Assert.That(ai.DeployPack(map.Grid, Vector2i.Zero, "Runner", 23, ref pack, 8), Is.Zero);
            var query = SEntMan.EntityQueryEnumerator<CMUAdminXenoComponent>();
            while (query.MoveNext(out var uid, out var member))
            {
                if (member.Pack != pack) continue;
                Assert.That(SEntMan.HasComponent<CMUCasteCoordinationComponent>(uid), Is.True);
                members.Add(uid);
            }

            Assert.That(members.Count, Is.EqualTo(8));
            var selected = 0;
            Assert.That(ai.XenoPanelState(ref selected, "").Members.Count, Is.EqualTo(8));
            Assert.That(selected, Is.EqualTo(pack!.Number));
            Assert.That(ai.OrderPack(pack, members, CMUXenoOrder.Fortify, Vector2i.Zero, "Pinwheel"), Is.True);
            Assert.That(pack.Site!.Modules, Is.Not.Empty);
            Assert.That(SEntMan.HasComponent<CMUPackTerrainComponent>(map.Grid), Is.False);
        });
        await Server.WaitRunTicks(120);
        await Server.WaitAssertion(() =>
        {
            var ai = Server.System<CMUXenoPackSystem>();
            Assert.That(members.Any(u => SEntMan.GetComponent<CMUXenoMarchComponent>(u).Panel != null), Is.True);
            Assert.That(ai.OrderPack(pack!, members, CMUXenoOrder.Release, Vector2i.Zero, "Auto"), Is.True);
            Assert.That(pack!.Site, Is.Null);
            Assert.That(members.All(u => SEntMan.GetComponent<CMUXenoMarchComponent>(u).Panel == null), Is.True);
        });
    }
}
