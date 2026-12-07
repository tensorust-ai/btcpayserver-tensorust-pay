using BTCPayServer.Abstractions.Contracts;
using BTCPayServer.Abstractions.Models;
using Microsoft.Extensions.DependencyInjection;

namespace BTCPayServer.Plugins.TensorustPay;

public class Plugin : BaseBTCPayServerPlugin
{
    public override IBTCPayServerPlugin.PluginDependency[] Dependencies { get; } =
    {
        new IBTCPayServerPlugin.PluginDependency { Identifier = nameof(BTCPayServer), Condition = ">=2.4.0" }
    };

    public override void Execute(IServiceCollection services)
    {
        services.AddSingleton<TensorustPayService>();
        services.AddUIExtension("store-integrations-nav", "TensorustPay/Nav");
        services.AddUIExtension("store-integrations-list", "TensorustPay/StoreIntegrationOption");
        // Checkout v2: a payment-method pill and the payment box shown when it is selected.
        services.AddUIExtension("checkout-payment-method", "TensorustPay/CheckoutPaymentMethodExtension");
        services.AddUIExtension("checkout-payment", "TensorustPay/CheckoutPaymentExtension");
        base.Execute(services);
    }
}
