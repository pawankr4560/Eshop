using Inventory.Infrastructure;
using Inventory.StockProvisioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

if (!InventoryStockProvisioningCommandParser.TryParse(args, out var command, out var parseError))
{
    Console.Error.WriteLine(parseError);
    return 2;
}

var builder = Host.CreateApplicationBuilder(Array.Empty<string>());
builder.Configuration.AddUserSecrets<InventoryStockProvisioningAssemblyMarker>(optional: true);
builder.Services.AddInventoryInfrastructure(builder.Configuration);
builder.Services.AddSingleton<InventoryStockProvisioner>();

using var host = builder.Build();
var hostStarted = false;
try
{
    await host.StartAsync();
    hostStarted = true;

    var provisioner = host.Services.GetRequiredService<InventoryStockProvisioner>();
    var result = await provisioner.ExecuteAsync(command!);
    switch (result.Status)
    {
        case InventoryStockProvisioningStatus.Created:
            Console.WriteLine($"Created inventory item for ProductId {result.ProductId} with opening quantity {result.AvailableQuantity}.");
            return 0;
        case InventoryStockProvisioningStatus.StockAdded:
            Console.WriteLine($"Added {result.Quantity} units to ProductId {result.ProductId}; available quantity is now {result.AvailableQuantity}.");
            return 0;
        case InventoryStockProvisioningStatus.AlreadyExists:
            Console.Error.WriteLine($"ProductId {result.ProductId} already exists. No stock was changed.");
            return 3;
        case InventoryStockProvisioningStatus.ProductNotFound:
            Console.Error.WriteLine($"ProductId {result.ProductId} does not exist in Inventory. No stock was changed.");
            return 3;
        case InventoryStockProvisioningStatus.ConcurrentUpdate:
            Console.Error.WriteLine($"Inventory for ProductId {result.ProductId} changed concurrently. No stock was added; check the current quantity and retry.");
            return 4;
        default:
            Console.Error.WriteLine("The stock operation returned an unsupported result.");
            return 1;
    }
}
catch (OptionsValidationException)
{
    Console.Error.WriteLine("InventoryConnection is not configured. Configure the Inventory Worker User Secret before running this tool.");
    return 2;
}
catch (Exception)
{
    Console.Error.WriteLine("The database operation failed. No successful provisioning was confirmed; check the database connection and try again.");
    return 1;
}
finally
{
    if (hostStarted)
        await host.StopAsync();
}

internal sealed class InventoryStockProvisioningAssemblyMarker
{
}
