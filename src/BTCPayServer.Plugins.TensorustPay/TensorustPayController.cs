using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Constants;
using BTCPayServer.Abstractions.Extensions;
using BTCPayServer.Abstractions.Models;
using BTCPayServer.Client;
using BTCPayServer.Client.Models;
using BTCPayServer.Payments;
using BTCPayServer.Services.Invoices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTCPayServer.Plugins.TensorustPay;

/// <summary>The store settings page.</summary>
[Authorize(AuthenticationSchemes = AuthenticationSchemes.Cookie)]
[Authorize(Policy = Policies.CanModifyStoreSettings, AuthenticationSchemes = AuthenticationSchemes.Cookie)]
[Route("plugins/{storeId}/TensorustPay")]
public class TensorustPayController : Controller
{
    private readonly TensorustPayService _service;

    public TensorustPayController(TensorustPayService service)
    {
        _service = service;
    }

    [HttpGet("")]
    public async Task<IActionResult> UpdateTensorustPaySettings(string storeId)
    {
        return View(await _service.GetSettings(storeId) ?? new TensorustPaySettings());
    }

    [HttpPost("")]
    public async Task<IActionResult> UpdateTensorustPaySettings(string storeId, TensorustPaySettings vm)
    {
        vm.Assets = (vm.Assets ?? Array.Empty<string>())
            .Where(a => TensorustPayAsset.Find(a) is not null)
            .Select(a => TensorustPayAsset.Find(a)!.Key)
            .Distinct()
            .ToArray();
        await _service.SetSettings(storeId, vm);
        TempData.SetStatusMessageModel(new StatusMessageModel
        {
            Severity = StatusMessageModel.StatusSeverity.Success,
            Message = "Tensorust Pay settings saved"
        });
        return RedirectToAction(nameof(UpdateTensorustPaySettings), new { storeId });
    }
}

/// <summary>Called by the checkout page: deposit addresses for an invoice, and their status.</summary>
[AllowAnonymous]
[Route("plugins/tensorust-pay")]
public class TensorustPayCheckoutController : Controller
{
    private static readonly PaymentMethodId BtcOnChain = PaymentTypes.CHAIN.GetPaymentMethodId("BTC");
    private readonly TensorustPayService _service;
    private readonly InvoiceRepository _invoiceRepository;

    public TensorustPayCheckoutController(TensorustPayService service, InvoiceRepository invoiceRepository)
    {
        _service = service;
        _invoiceRepository = invoiceRepository;
    }

    public class DepositRequestModel
    {
        public string? Asset { get; set; }
        public string? RefundTo { get; set; }
    }

    private IActionResult Error(int status, string code, string message) =>
        StatusCode(status, new { code, error = message });

    /// <summary>
    /// A single-use address for paying the invoice's remaining bitcoin amount with another coin. The amount and the
    /// destination come from the invoice itself (its on-chain bitcoin address and amount due), never from the browser.
    /// </summary>
    [HttpPost("invoices/{invoiceId}/deposit")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> CreateDeposit(string invoiceId, [FromBody] DepositRequestModel request, CancellationToken cancellationToken)
    {
        var invoice = await _invoiceRepository.GetInvoice(invoiceId);
        if (invoice is null)
            return Error(404, "invoice-not-found", "Invoice not found.");
        var settings = await _service.GetSettings(invoice.StoreId);
        if (settings?.Enabled is not true)
            return Error(404, "disabled", "Tensorust Pay is not enabled for this store.");
        if (invoice.Status != InvoiceStatus.New)
            return Error(409, "invoice-not-open", "This invoice is no longer waiting for payment.");
        var asset = TensorustPayAsset.Find(request?.Asset);
        if (asset is null || !settings.OfferedAssets().Contains(asset))
            return Error(400, "asset", "Choose one of the coins offered by this store.");
        var prompt = invoice.GetPaymentPrompt(BtcOnChain);
        if (prompt is null)
            return Error(409, "no-onchain", "This invoice cannot be paid on-chain in bitcoin, so other coins cannot be converted for it.");
        if (!prompt.Activated || string.IsNullOrEmpty(prompt.Destination))
            return Error(409, "activate-onchain", "Select Bitcoin (on-chain) once, then come back to pay with another coin.");
        var due = prompt.Calculate().Due;
        if (due <= 0)
            return Error(409, "nothing-due", "Nothing is left to pay on this invoice.");
        if (asset.RefundAddressRequired && string.IsNullOrWhiteSpace(request?.RefundTo))
            return Error(400, "refund-required", $"Enter your {asset.Name} address for refunds.");
        var (status, body) = await _service.CreateDeposit(invoice.Id, asset, prompt.Destination, TensorustPayAsset.SatoshisFromBtc(due), request?.RefundTo, cancellationToken);
        return StatusCode(status >= 500 ? 502 : status, body);
    }

    /// <summary>Status of a deposit address (what arrived, what was delivered).</summary>
    [HttpGet("deposits/{address}")]
    public async Task<IActionResult> DepositStatus(string address, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(address) || address.Length > 128 || !address.All(char.IsLetterOrDigit))
            return Error(400, "address", "Invalid deposit address.");
        var (status, body) = await _service.DepositStatus(address, cancellationToken);
        return StatusCode(status >= 500 ? 502 : status, body);
    }
}
