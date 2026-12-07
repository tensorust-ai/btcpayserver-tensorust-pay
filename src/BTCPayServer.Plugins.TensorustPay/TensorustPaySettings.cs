using System;
using System.Collections.Generic;
using System.Linq;

namespace BTCPayServer.Plugins.TensorustPay;

/// <summary>Per-store settings.</summary>
public class TensorustPaySettings
{
    public bool Enabled { get; set; }

    /// <summary>
    /// Coins offered at checkout, as Tensorust Pay asset keys (for example "usdt-tron"). Empty offers every asset
    /// Tensorust Pay accepts.
    /// </summary>
    public string[] Assets { get; set; } = Array.Empty<string>();

    /// <summary>Show each selected coin as its own payment method instead of one "Other coins" button.</summary>
    public bool ShowAssetsAsPaymentMethods { get; set; }

    /// <summary>The assets to offer, in catalog order, restricted to known keys.</summary>
    public IReadOnlyList<TensorustPayAsset> OfferedAssets()
    {
        var chosen = (Assets ?? Array.Empty<string>())
            .Select(a => a?.Trim().ToLowerInvariant())
            .Where(a => !string.IsNullOrEmpty(a))
            .ToHashSet();
        return TensorustPayAsset.Catalog
            .Where(a => chosen.Count == 0 || chosen.Contains(a.Key))
            .ToList();
    }
}
