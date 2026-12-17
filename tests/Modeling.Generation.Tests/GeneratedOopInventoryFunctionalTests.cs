using Pilot.Inventory.FunctionalTests;

namespace Modeling.Generation.Tests;

public sealed class GeneratedOopInventoryFunctionalTests : InventoryFunctionalSuiteBase
{
    protected override IInventoryDriver CreateDriver() => new GeneratedOopInventoryDriver();
}
