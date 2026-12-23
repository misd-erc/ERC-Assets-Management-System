using PortalDB.Entities.ASSET.Booking;

namespace Tests.Booking;

public class BookingTransferTests
{
    [Theory]
    [InlineData("PPE", 100)]
    [InlineData("SE", 100000)]
    public void SupplyTransferPreservesEveryUnitInTheChosenGroup(string destination, int cost)
    {
        TestSettingsInitializer.Initialize();
        var item = new TblAssetBookingItem
        {
            Id = 12, Group = "Supply", Code = "SQ", Quantity = 5, UnitCost = cost,
            SupplyIARId = 3, DeliveryRecordItemId = 8
        };

        var units = item.TransferTo(destination).Prepend(item).ToList();

        Assert.Equal(5, units.Count);
        for (int index = 0; index < units.Count; index++)
        {
            var unit = units[index];
            Assert.Equal(index == 0 ? 12 : 0, unit.Id);
            Assert.Equal(1, unit.Quantity);
            Assert.Equal(index + 1, unit.UnitSequence);
            Assert.Equal($"SQ-{index + 1:D3}", unit.SuggestedPropertyNumber);
            Assert.Equal(3, unit.SupplyIARId);
            Assert.Equal(8, unit.DeliveryRecordItemId);
            Assert.Equal(cost, unit.UnitCost);
            Assert.Equal("Pending", unit.Status);
            Assert.Equal(destination, unit.EffectiveGroup(1, 50000));
        }

        var first = units[0];
        Assert.Empty(first.TransferTo("Supply"));
        Assert.Equal("Supply", first.EffectiveGroup(1));
        Assert.Empty(first.TransferTo(destination));
        Assert.Equal("SQ-001", first.SuggestedPropertyNumber);
    }

    [Theory]
    [InlineData("PPE", "SE", 2, 70000)]
    [InlineData("SE", "PPE", 3, 200)]
    [InlineData("PPE", "Supply", 2, 70000)]
    [InlineData("SE", "Supply", 3, 200)]
    public void SingleUnitTransferOverridesAutomaticClassification(string source, string destination, int type, int cost)
    {
        var item = new TblAssetBookingItem { Group = source, Quantity = 1, UnitSequence = 4, UnitCost = cost };
        Assert.Equal(source, item.EffectiveGroup(type));
        Assert.Empty(item.TransferTo(destination));
        Assert.Equal(destination, item.EffectiveGroup(type));
        Assert.Equal(4, item.UnitSequence);
    }
}
