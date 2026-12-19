using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Models;

namespace BusyShop.BusyShopCode.Relics;

public sealed class BusyShopRelicPool : CustomRelicPoolModel
{
    public override bool IsShared => true;

    protected override IEnumerable<RelicModel> GenerateAllRelics()
    {
        yield return ModelDb.Relic<BargainBell>();
        yield return ModelDb.Relic<PackageService>();
        yield return ModelDb.Relic<EternalRuin>();
    }
}
