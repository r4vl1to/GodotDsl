using Pilot.Inventory.FunctionalTests;

namespace Modeling.Generation.Tests;

public sealed class GeneratedEcsInventoryFunctionalTests : InventoryFunctionalSuiteBase
{
    protected override IInventoryDriver CreateDriver() => new GeneratedEcsInventoryDriver();
}
