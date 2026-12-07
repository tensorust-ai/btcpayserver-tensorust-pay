using BTCPayServer.Plugins.TensorustPay;

namespace BTCPayServer.Plugins.TensorustPay.Tests;

public class TensorustPayAssetTests
{
    private const string InvoiceAddress = "bc1qn0976gh3lvuz3px7nxxg3fyyyl2f29x0rplu9s";

    [Fact]
    public void CatalogKeysAreUniqueAndNeverBitcoin()
    {
        var keys = TensorustPayAsset.Catalog.Select(a => a.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.DoesNotContain(TensorustPayAsset.Catalog, a => a.Chain == "bitcoin");
        Assert.All(TensorustPayAsset.Catalog, a => Assert.Matches("^[a-z]+-[a-z]+$", a.Key));
        Assert.Equal("usdt-tron", TensorustPayAsset.Find(" USDT-TRON ")!.Key);
        Assert.Null(TensorustPayAsset.Find("btc-bitcoin"));
        Assert.Null(TensorustPayAsset.Find(null));
    }

    [Theory]
    [InlineData("0.001", 100_000)]
    [InlineData("0.00123456", 123_456)]
    [InlineData("0.000000011", 2)] // a fraction of a satoshi rounds up, so the invoice is never underpaid
    [InlineData("1", 100_000_000)]
    public void BitcoinAmountsBecomeSatoshis(string btc, long sats)
    {
        Assert.Equal(sats, TensorustPayAsset.SatoshisFromBtc(btc));
    }

    [Fact]
    public void ZeroOrNegativeAmountsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TensorustPayAsset.SatoshisFromBtc(0m));
        Assert.Throws<ArgumentOutOfRangeException>(() => TensorustPayAsset.SatoshisFromBtc(-1m));
    }

    [Fact]
    public void DepositRequestPaysTheInvoiceAddressExactly()
    {
        var body = TensorustPayAsset.Find("usdc-base")!.DepositRequest(InvoiceAddress, 100_000, null);
        Assert.Equal("base", body["chain"]);
        Assert.Equal("0x833589fcd6edb6e08f4c7c32d4f71b54bda02913", body["sell_token"]);
        Assert.Equal("bitcoin", body["dest_chain"]);
        Assert.Equal("BTC", body["buy_token"]);
        Assert.Equal(InvoiceAddress, body["recipient"]);
        Assert.Equal("100000", body["buy_amount"]);
        // Relay refunds the sending address when refund_to is the chain's native-currency address.
        Assert.Equal("0x0000000000000000000000000000000000000000", body["refund_to"]);
    }

    [Fact]
    public void RefundAddresses()
    {
        Assert.Equal("11111111111111111111111111111111", TensorustPayAsset.Find("usdt-solana")!.DepositRequest(InvoiceAddress, 1, " ")["refund_to"]);
        var tron = TensorustPayAsset.Find("usdt-tron")!;
        Assert.True(tron.RefundAddressRequired);
        Assert.Throws<ArgumentException>(() => tron.DepositRequest(InvoiceAddress, 1, null));
        Assert.Equal("TLsV52sRDL79HXGGm9yzwKibb6BeruhUzy", tron.DepositRequest(InvoiceAddress, 1, " TLsV52sRDL79HXGGm9yzwKibb6BeruhUzy ")["refund_to"]);
        Assert.Throws<ArgumentException>(() => tron.DepositRequest("", 1, "TLsV52sRDL79HXGGm9yzwKibb6BeruhUzy"));
    }

    [Fact]
    public void SettingsOfferKnownAssetsInCatalogOrder()
    {
        Assert.Equal(TensorustPayAsset.Catalog.Count, new TensorustPaySettings().OfferedAssets().Count);
        var settings = new TensorustPaySettings { Assets = new[] { "SOL-SOLANA", "usdt-tron", "not-a-coin", "" } };
        Assert.Equal(new[] { "usdt-tron", "sol-solana" }, settings.OfferedAssets().Select(a => a.Key));
    }
}
