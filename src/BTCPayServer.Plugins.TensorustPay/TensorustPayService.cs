using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using BTCPayServer.Abstractions.Contracts;
using Microsoft.Extensions.Caching.Memory;

namespace BTCPayServer.Plugins.TensorustPay;

/// <summary>Store settings, and the calls to the Tensorust Pay API (deposit addresses and their status).</summary>
public class TensorustPayService
{
    private readonly IStoreRepository _storeRepository;
    private readonly IMemoryCache _memoryCache;
    private readonly IHttpClientFactory _httpClientFactory;

    public TensorustPayService(IStoreRepository storeRepository, IMemoryCache memoryCache, IHttpClientFactory httpClientFactory)
    {
        _storeRepository = storeRepository;
        _memoryCache = memoryCache;
        _httpClientFactory = httpClientFactory;
    }

    private static string SettingsKey(string storeId) => $"{nameof(TensorustPaySettings)}_{storeId}";

    public async Task<TensorustPaySettings?> GetSettings(string? storeId)
    {
        if (string.IsNullOrEmpty(storeId))
            return null;
        return await _memoryCache.GetOrCreateAsync(SettingsKey(storeId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            return await _storeRepository.GetSettingAsync<TensorustPaySettings>(storeId, nameof(TensorustPaySettings));
        });
    }

    public async Task SetSettings(string storeId, TensorustPaySettings settings)
    {
        await _storeRepository.UpdateSetting(storeId, nameof(TensorustPaySettings), settings);
        _memoryCache.Set(SettingsKey(storeId), settings, TimeSpan.FromMinutes(10));
    }

    private HttpClient Client()
    {
        var client = _httpClientFactory.CreateClient(nameof(TensorustPayService));
        client.BaseAddress = new Uri(TensorustPayAsset.ApiBase);
        client.Timeout = TimeSpan.FromSeconds(30);
        return client;
    }

    /// <summary>
    /// A single-use deposit address that pays the invoice address exactly `satoshis`. The same invoice, asset and refund
    /// address get the same deposit address for 15 minutes, so reloading the checkout does not create new ones.
    /// </summary>
    public async Task<(int Status, JsonElement Body)> CreateDeposit(string invoiceId, TensorustPayAsset asset, string invoiceAddress, long satoshis, string? refundTo, CancellationToken cancellationToken)
    {
        var request = asset.DepositRequest(invoiceAddress, satoshis, refundTo);
        var cacheKey = $"TensorustPayDeposit_{invoiceId}_{asset.Key}_{request["refund_to"]}_{satoshis}";
        if (_memoryCache.TryGetValue(cacheKey, out JsonElement cached))
            return (200, cached);
        using var content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");
        using var response = await Client().PostAsync("/api/swap/deposit", content, cancellationToken);
        var body = await ReadJson(response, cancellationToken);
        if (response.IsSuccessStatusCode)
            _memoryCache.Set(cacheKey, body, TimeSpan.FromMinutes(15));
        return ((int)response.StatusCode, body);
    }

    /// <summary>What arrived at a deposit address and what was delivered (GET /api/swap/deposit?address=).</summary>
    public async Task<(int Status, JsonElement Body)> DepositStatus(string depositAddress, CancellationToken cancellationToken)
    {
        using var response = await Client().GetAsync($"/api/swap/deposit?address={Uri.EscapeDataString(depositAddress)}", cancellationToken);
        return ((int)response.StatusCode, await ReadJson(response, cancellationToken));
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, string> { ["error"] = $"Tensorust Pay returned HTTP {(int)response.StatusCode}" }));
            return doc.RootElement.Clone();
        }
    }
}
