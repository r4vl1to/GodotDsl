using Pilot.Inventory.FunctionalTests;

namespace Pilot.Inventory.Tests;

public sealed class ManualInventoryFunctionalTests : InventoryFunctionalSuiteBase
{
    protected override IInventoryDriver CreateDriver() => new ManualFrifloInventoryDriver();
}
