using Dalamud.Plugin.Services;
using NetStone;
using NetStone.Search.Character;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AchievementPlatePlugin.Services;

public enum AchievementLookupStatus
{
    Found,
    Private,
    Unavailable
}

public readonly record struct AchievementLookupResult(
    AchievementLookupStatus Status,
    int? Points = null,
    int? TotalAchievements = null,
    string? LatestAchievementName = null,
    DateTime? LatestAchievementDate = null);

public sealed class AchievementService(IPluginLog log) : IDisposable
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);
    private const int CachePruneThreshold = 200;

    private readonly IPluginLog log = log;
    private readonly ConcurrentDictionary<string, (AchievementLookupResult Result, DateTimeOffset CachedAt)> scoreCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task<AchievementLookupResult>> inFlightLookups = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim clientInitLock = new(1, 1);
    private LodestoneClient? lodestoneClient;

    public void Dispose()
    {
        (lodestoneClient as IDisposable)?.Dispose();
        lodestoneClient = null;
        clientInitLock.Dispose();
    }

    private async Task<LodestoneClient> GetOrCreateClientAsync()
    {
        if (lodestoneClient != null)
            return lodestoneClient;

        await clientInitLock.WaitAsync().ConfigureAwait(false);
        try
        {
            lodestoneClient ??= await LodestoneClient.GetClientAsync().ConfigureAwait(false);

            return lodestoneClient;
        }
        finally
        {
            clientInitLock.Release();
        }
    }

    public async Task<AchievementLookupResult> GetTotalAchievementPointsAsync(string characterName, string world, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var cacheKey = $"{characterName}@{world}";
        if (scoreCache.TryGetValue(cacheKey, out var cached))
        {
            if (now - cached.CachedAt < CacheDuration)
            {
                log.Debug($"Cache hit for {characterName} ({world}): {cached.Result.Status} ({cached.Result.Points?.ToString() ?? "-"})");
                return cached.Result;
            }

            scoreCache.TryRemove(cacheKey, out _);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Deduplicate concurrent/rapidly-reopened lookups for the same character
        var lookupTask = inFlightLookups.GetOrAdd(cacheKey, _ => FetchAndCleanupAsync(cacheKey, characterName, world));
        return await lookupTask.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<AchievementLookupResult> FetchAndCleanupAsync(string cacheKey, string characterName, string world)
    {
        try
        {
            return await FetchFromLodestoneAsync(cacheKey, characterName, world).ConfigureAwait(false);
        }
        finally
        {
            inFlightLookups.TryRemove(cacheKey, out _);
        }
    }

    private async Task<AchievementLookupResult> FetchFromLodestoneAsync(string cacheKey, string characterName, string world)
    {
        try
        {
            var client = await GetOrCreateClientAsync().ConfigureAwait(false);

            var searchResponse = await client.SearchCharacter(new CharacterSearchQuery
            {
                CharacterName = characterName,
                World = world
            }).ConfigureAwait(false);

            var lodestoneCharacter = searchResponse?.Results
                .FirstOrDefault(entry => string.Equals(entry.Name, characterName, StringComparison.OrdinalIgnoreCase));

            if (lodestoneCharacter?.Id == null)
            {
                log.Debug($"Character not found on Lodestone: {characterName} ({world}).");
                return new AchievementLookupResult(AchievementLookupStatus.Unavailable);
            }

            var achievementPage = await client.GetCharacterAchievement(lodestoneCharacter.Id).ConfigureAwait(false);

            if (achievementPage == null)
            {
                log.Debug($"Character achievements page not found: {characterName} ({world}).");
                return new AchievementLookupResult(AchievementLookupStatus.Unavailable);
            }

            int points;
            try
            {
                points = achievementPage.AchievementPoints;
            }
            catch (FormatException)
            {
                // NetStone throws FormatException when a character's Lodestone achievements are set to private
                log.Debug($"Achievements are private for {characterName} ({world}).");
                var privateResult = new AchievementLookupResult(AchievementLookupStatus.Private);
                CacheResult(cacheKey, privateResult);
                return privateResult;
            }

            int? totalAchievements = null;
            try
            {
                totalAchievements = achievementPage.TotalAchievements;
            }
            catch
            {
                // Optional detail; ignore if unavailable
            }

            string? latestName = null;
            DateTime? latestDate = null;
            try
            {
                var latest = achievementPage.Achievements?.FirstOrDefault();
                if (latest != null && !string.IsNullOrWhiteSpace(latest.Name))
                {
                    latestName = latest.Name;
                    latestDate = latest.TimeAchieved;
                }
            }
            catch
            {
                // Optional detail; ignore if unavailable
            }

            log.Debug($"Total achievement points for {characterName} ({world}): {points}");
            var foundResult = new AchievementLookupResult(
                AchievementLookupStatus.Found,
                points,
                totalAchievements,
                latestName,
                latestDate);
            CacheResult(cacheKey, foundResult);

            return foundResult;
        }
        catch (HttpRequestException e)
        {
            log.Error($"Lodestone request failed for {characterName} ({world}): {e.Message}");
            return new AchievementLookupResult(AchievementLookupStatus.Unavailable);
        }
    }

    private void CacheResult(string key, AchievementLookupResult result)
    {
        var now = DateTimeOffset.UtcNow;
        if (scoreCache.Count >= CachePruneThreshold)
        {
            PruneExpiredEntries(now);
        }

        scoreCache[key] = (result, now);
    }

    private void PruneExpiredEntries(DateTimeOffset now)
    {
        foreach (var kvp in scoreCache)
        {
            if (now - kvp.Value.CachedAt >= CacheDuration)
            {
                scoreCache.TryRemove(kvp.Key, out _);
            }
        }
    }
}
