using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BTCPayServer.Plugins.TensorustPay;

/// <summary>
/// A coin a customer can pay with, as Tensorust Pay names it (GET https://qstate.tensorust.com/api/pay/assets).
/// Chain and Token are what POST /api/swap/deposit expects as chain and sell_token.
/// </summary>
public record TensorustPayAsset(string Key, string Symbol, string Chain, string Token, string Name, bool RefundAddressRequired)
{
    public const string ApiBase = "https://qstate.tensorust.com";

    public static readonly IReadOnlyList<TensorustPayAsset> Catalog = new List<TensorustPayAsset>
    {
        new("usdt-tron", "USDT", "tron", "TR7NHqjeKQxGTCi8q8ZY4pL8otSzgjLj6t", "USDT on Tron (TRC-20)", true),
        new("usdt-ethereum", "USDT", "ethereum", "0xdac17f958d2ee523a2206206994597c13d831ec7", "USDT on Ethereum", false),
        new("usdt-arbitrum", "USDT", "arbitrum", "0xfd086bc7cd5c481dcc9c85ebe478a1c0b69fcbb9", "USDT on Arbitrum", false),
        new("usdt-bsc", "USDT", "bsc", "0x55d398326f99059ff775485246999027b3197955", "USDT on BNB Chain", false),
        new("usdt-polygon", "USDT", "polygon", "0xc2132d05d31c914a87c6611c10748aeb04b58e8f", "USDT on Polygon", false),
        new("usdt-solana", "USDT", "solana", "Es9vMFrzaCERmJfrF4H2FYD4KCoNkY11McCe8BenwNYB", "USDT on Solana", false),
        new("usdc-base", "USDC", "base", "0x833589fcd6edb6e08f4c7c32d4f71b54bda02913", "USDC on Base", false),
        new("usdc-ethereum", "USDC", "ethereum", "0xa0b86991c6218b36c1d19d4a2e9eb0ce3606eb48", "USDC on Ethereum", false),
        new("usdc-arbitrum", "USDC", "arbitrum", "0xaf88d065e77c8cc2239327c5edb3a432268e5831", "USDC on Arbitrum", false),
        new("usdc-optimism", "USDC", "optimism", "0x0b2c639c533813f4aa9d7837caf62653d097ff85", "USDC on Optimism", false),
        new("usdc-polygon", "USDC", "polygon", "0x3c499c542cef5e3811e1192ce70d8cc03d5c3359", "USDC on Polygon", false),
        new("usdc-bsc", "USDC", "bsc", "0x8ac76a51cc950d9822d68b83fe1ad97b32cd580d", "USDC on BNB Chain", false),
        new("usdc-avalanche", "USDC", "avalanche", "0xb97ef9ef8734c71904d8002f8b6bc66dd9c48a6e", "USDC on Avalanche", false),
        new("usdc-solana", "USDC", "solana", "EPjFWdd5AufqSSqeM2qN1xzybapC8G4wEGGkZwyTDt1v", "USDC on Solana", false),
        new("eth-ethereum", "ETH", "ethereum", "native", "ETH on Ethereum", false),
        new("eth-base", "ETH", "base", "native", "ETH on Base", false),
        new("eth-arbitrum", "ETH", "arbitrum", "native", "ETH on Arbitrum", false),
        new("eth-optimism", "ETH", "optimism", "native", "ETH on Optimism", false),
        new("sol-solana", "SOL", "solana", "SOL", "Solana (SOL)", false),
        new("bnb-bsc", "BNB", "bsc", "native", "BNB on BNB Chain", false),
        new("trx-tron", "TRX", "tron", "TRX", "Tron (TRX)", true),
    };

    public static TensorustPayAsset? Find(string? key) =>
        Catalog.FirstOrDefault(a => string.Equals(a.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A BTC amount (as BTCPay shows it, for example "0.00123456") in satoshis, rounded up so the invoice is never underpaid.</summary>
    public static long SatoshisFromBtc(decimal btc)
    {
        if (btc <= 0) throw new ArgumentOutOfRangeException(nameof(btc), "amount must be positive");
        return (long)decimal.Ceiling(btc * 100_000_000m);
    }

    public static long SatoshisFromBtc(string btc) =>
        SatoshisFromBtc(decimal.Parse(btc, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture));

    /// <summary>
    /// The POST /api/swap/deposit body for paying `satoshis` to a BTCPay invoice address with this asset: a single-use
    /// exact-output address that delivers exactly that many satoshis, refunds going to refundTo (or the sender).
    /// </summary>
    public Dictionary<string, string> DepositRequest(string invoiceBtcAddress, long satoshis, string? refundTo)
    {
        if (string.IsNullOrWhiteSpace(invoiceBtcAddress)) throw new ArgumentException("the invoice has no on-chain bitcoin address", nameof(invoiceBtcAddress));
        if (satoshis <= 0) throw new ArgumentOutOfRangeException(nameof(satoshis));
        var refund = string.IsNullOrWhiteSpace(refundTo) ? SenderRefund() : refundTo.Trim();
        if (refund is null) throw new ArgumentException($"a refund address is required when paying with {Name}", nameof(refundTo));
        return new Dictionary<string, string>
        {
            ["chain"] = Chain,
            ["sell_token"] = Token,
            ["dest_chain"] = "bitcoin",
            ["buy_token"] = "BTC",
            ["recipient"] = invoiceBtcAddress.Trim(),
            ["buy_amount"] = satoshis.ToString(CultureInfo.InvariantCulture),
            ["refund_to"] = refund,
        };
    }

    /// <summary>Relay refunds the sending address when refundTo is the chain's native-currency address; Tron cannot.</summary>
    public string? SenderRefund() => Chain switch
    {
        "solana" => "11111111111111111111111111111111",
        "tron" => null,
        _ => "0x0000000000000000000000000000000000000000",
    };
}
