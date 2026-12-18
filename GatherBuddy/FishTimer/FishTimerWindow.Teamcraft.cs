using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace GatherBuddy.FishTimer;

public partial class FishTimerWindow
{
    private static readonly HttpClient TeamcraftClient = new() { Timeout = TimeSpan.FromSeconds(8) };
    private (uint Spot, uint Bait, (byte Modest, byte Ambitious) Lures) _teamcraftKey;
    private Task<Dictionary<uint, long>?>? _teamcraftRequest;
    private Dictionary<uint, long>? _teamcraftCounts;
    private DateTime _teamcraftNextRequest;

    private bool UpdateTeamcraft(uint spotId, uint baitId, (byte Modest, byte Ambitious) lureStacks)
    {
        if (spotId == 0 || baitId == 0)
        {
            return false;
        }

        if (_teamcraftKey != (spotId, baitId, lureStacks))
        {
            // Wait for the previous request before starting another.
            if (_teamcraftRequest is { IsCompleted: false })
            {
                return false;
            }

            _teamcraftKey = (spotId, baitId, lureStacks);
            _teamcraftRequest = null;
            _teamcraftCounts = null;
            _teamcraftNextRequest = DateTime.MinValue;
        }

        if (_teamcraftRequest is { IsCompletedSuccessfully: true } request)
        {
            _teamcraftCounts = request.Result;
            _teamcraftRequest = null;
            _teamcraftNextRequest = DateTime.UtcNow.AddMinutes(_teamcraftCounts is null ? 1 : 10);
            return true;
        }

        if (_teamcraftRequest is null && DateTime.UtcNow >= _teamcraftNextRequest)
        {
            _teamcraftRequest = ReadTeamcraftCounts(spotId, baitId, lureStacks);
        }

        return false;
    }

    private static async Task<Dictionary<uint, long>?> ReadTeamcraftCounts(uint spotId, uint baitId,
        (byte Modest, byte Ambitious) lureStacks)
    {
        const string query = """
            query CatchCounts($spot: Int!, $bait: Int!, $modest: Int!, $ambitious: Int!) {
              baits_per_fish_per_spot(where: {
                spot: {_eq: $spot}, baitId: {_eq: $bait}, itemId: {_gt: 1}, occurences: {_gt: 1}
                mLure: {_eq: $modest}, aLure: {_eq: $ambitious}
              }) { itemId occurences }
            }
            """;

        try
        {
            using var response = await TeamcraftClient.PostAsJsonAsync(
                "https://gubal.ffxivteamcraft.com/graphql",
                new { query, variables = new { spot = spotId, bait = baitId, modest = lureStacks.Modest, ambitious = lureStacks.Ambitious } })
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var json = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (json["data"]?["baits_per_fish_per_spot"] is not JArray rows)
            {
                return null;
            }

            var counts = new Dictionary<uint, long>();
            foreach (var row in rows)
            {
                var id = row.Value<uint>("itemId");
                counts[id] = counts.GetValueOrDefault(id) + row.Value<long>("occurences");
            }

            return counts;
        }
        catch (Exception exception)
        {
            GatherBuddy.Log.Debug($"Teamcraft catch counts unavailable: {exception.Message}");
            return null;
        }
    }
}
