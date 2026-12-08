using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using Util;

/// <summary>One day's Price Is Nice puzzle: the Steam games to guess, in play order.</summary>
public sealed class PriceIsNicePuzzle
{
    /// <summary>The UTC puzzle date these games were picked for.</summary>
    public readonly string PuzzleDate;

    /// <summary>Exactly <see cref="PuzzleService.PriceIsNiceGamesPerDay"/> games, in play order.</summary>
    public readonly IReadOnlyList<PriceIsNiceGame> Games;

    public PriceIsNicePuzzle(string puzzleDate, IReadOnlyList<PriceIsNiceGame> games)
    {
        PuzzleDate = puzzleDate;
        Games = games;
    }
}

/// <summary>One game of a day's puzzle: the Steam game, its price and its screenshots.</summary>
public sealed class PriceIsNiceGame
{
    public readonly string Name;
    public readonly string ShortDescription;

    /// <summary>The US price in dollars, e.g. 9.99.</summary>
    public readonly double ActualPrice;

    /// <summary>The price as Steam formats it, e.g. <c>$9.99</c>.</summary>
    public readonly string PriceFormatted;

    /// <summary>
    /// Downloaded screenshots, in Steam's order. May be fewer than the game has, or none. Empty
    /// until <see cref="ScreenshotsLoaded"/>: only the first game's are in when the puzzle is ready.
    /// </summary>
    public IReadOnlyList<Sprite> Screenshots => screenshots;

    /// <summary>
    /// Whether the screenshot download has finished, successfully or not. The first game's are
    /// always loaded; the later games' finish in the background (see <see cref="PriceIsNiceLoader.WaitForScreenshotsAsync"/>).
    /// </summary>
    public bool ScreenshotsLoaded { get; private set; }

    List<Sprite> screenshots = new();

    public PriceIsNiceGame(PriceIsNicePuzzleData data)
    {
        Name = data.name;
        ShortDescription = data.shortDescription ?? "";
        ActualPrice = data.price.cents / 100.0;
        PriceFormatted = data.price.formatted;
    }

    internal void SetScreenshots(List<Sprite> sprites)
    {
        screenshots = sprites ?? new List<Sprite>();
        ScreenshotsLoaded = true;
    }
}

/// <summary>
/// Gets the day's Price Is Nice games from the server and downloads their screenshots, and keeps the
/// result across scene loads. The main menu calls <see cref="Preload"/> so the game scene usually
/// opens with everything ready; the game calls <see cref="WaitAsync"/>, which also starts the load
/// if nobody did.
/// </summary>
/// <remarks>
/// The server picks the games for a date once and serves them to everyone
/// (<c>GET /games/price-is-nice/puzzle</c>), so every player gets the same games in the same order.
/// Screenshots come straight from Steam's CDN.
/// </remarks>
public static class PriceIsNiceLoader
{
    public enum LoadState { Idle, Loading, Ready, Failed }

    const int MaxScreenshots = 4;       // per game; full-size screenshots are ~8 MB each in memory, and all three games stay loaded
    const int PuzzleAttempts = 3;       // the first request of a day can take a while: the server asks Steam
    const float RetryDelaySeconds = 3f;
    const int ScreenshotTimeoutSeconds = 20;

    static string loadDate;       // date of the current or last load
    static int generation;        // bumped per load; a load whose number is stale discards its result
    static PriceIsNicePuzzle current;
    static bool removedOldAppList;

    /// <summary>State of the load for the date last passed to <see cref="Preload"/>.</summary>
    public static LoadState State { get; private set; }

    // Statics survive between Play sessions when domain reload is disabled, but the sprites don't.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        loadDate = null;
        generation++;
        current = null;
        State = LoadState.Idle;
    }

    /// <summary>
    /// Starts loading the puzzle for <paramref name="puzzleDate"/> in the background. Does nothing
    /// if it is already loading or loaded; retries after a failure. A different date replaces (and
    /// frees) the previous puzzle.
    /// </summary>
    public static void Preload(string puzzleDate)
    {
        if (loadDate == puzzleDate && (State == LoadState.Loading || State == LoadState.Ready)) return;

        RemoveOldAppList();
        Release();
        loadDate = puzzleDate;
        State = LoadState.Loading;
        Load(puzzleDate, ++generation);
    }

    /// <summary>
    /// The puzzle for <paramref name="puzzleDate"/>, starting the load if needed. Null if it
    /// couldn't be loaded (offline, or the server couldn't provide it). Await exactly once.
    /// </summary>
    public static async Awaitable<PriceIsNicePuzzle> WaitAsync(string puzzleDate)
    {
        Preload(puzzleDate);
        while (State == LoadState.Loading && loadDate == puzzleDate)
            await Awaitable.NextFrameAsync();

        return State == LoadState.Ready && current != null && current.PuzzleDate == puzzleDate ? current : null;
    }

    static async void Load(string puzzleDate, int loadGeneration)
    {
        PriceIsNicePuzzle result = null;
        try
        {
            result = await LoadPuzzle(puzzleDate, loadGeneration);
        }
        catch (OperationCanceledException)
        {
            return; // Play mode ended; ResetStatics starts over next time
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }

        if (loadGeneration != generation)
        {
            DestroySprites(result?.Games); // superseded by a newer load
            return;
        }

        current = result;
        State = result != null ? LoadState.Ready : LoadState.Failed;
    }

    static async Awaitable<PriceIsNicePuzzle> LoadPuzzle(string puzzleDate, int loadGeneration)
    {
        PuzzleResult r = default;
        for (int attempt = 1; attempt <= PuzzleAttempts; attempt++)
        {
            r = await Services.Puzzles.GetPriceIsNiceAsync(puzzleDate);
            if (loadGeneration != generation) return null;
            if (r.Outcome != PuzzleOutcome.Unavailable) break;
            if (attempt < PuzzleAttempts) await Awaitable.WaitForSecondsAsync(RetryDelaySeconds);
        }

        if (!r.Ok)
        {
            Debug.LogWarning($"Price Is Nice: no puzzle for {puzzleDate} ({r.Outcome}).");
            return null;
        }

        var games = new List<PriceIsNiceGame>();
        foreach (PriceIsNicePuzzleData data in r.Games) games.Add(new PriceIsNiceGame(data));

        // Only the first game's screenshots are needed to start playing, so the puzzle is ready as
        // soon as they're in; the other games download in the background, in play order
        List<Sprite> first = await DownloadScreenshots(r.Games[0].screenshots);
        if (loadGeneration != generation)
        {
            DestroySprites(first);
            return null;
        }
        games[0].SetScreenshots(first);

        DownloadRemainingScreenshots(r.Games, games, loadGeneration);
        return new PriceIsNicePuzzle(puzzleDate, games);
    }

    // One game at a time, so the next game's screenshots get all the bandwidth and arrive first
    static async void DownloadRemainingScreenshots(IReadOnlyList<PriceIsNicePuzzleData> data,
        List<PriceIsNiceGame> games, int loadGeneration)
    {
        try
        {
            for (int i = 1; i < games.Count; i++)
            {
                List<Sprite> sprites = await DownloadScreenshots(data[i].screenshots);
                if (loadGeneration != generation)
                {
                    // Superseded (new date, or Play mode restarted): this puzzle was already
                    // released, so free what arrived late and finish the rest empty
                    DestroySprites(sprites);
                    for (int j = i; j < games.Count; j++) games[j].SetScreenshots(null);
                    return;
                }
                games[i].SetScreenshots(sprites);
            }
        }
        catch (OperationCanceledException)
        {
            // Play mode ended; ResetStatics starts over next time
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            foreach (PriceIsNiceGame game in games)
                if (!game.ScreenshotsLoaded) game.SetScreenshots(null); // play on without them
        }
    }

    /// <summary>
    /// Waits until <paramref name="game"/>'s screenshots have finished downloading. Returns at once
    /// if they have; they may be empty if the downloads failed.
    /// </summary>
    public static async Awaitable WaitForScreenshotsAsync(PriceIsNiceGame game)
    {
        while (!game.ScreenshotsLoaded) await Awaitable.NextFrameAsync();
    }

    // ---------- Screenshots ----------

    /// <summary>Downloads up to <see cref="MaxScreenshots"/> screenshots in parallel. Failed ones are skipped.</summary>
    static async Awaitable<List<Sprite>> DownloadScreenshots(string[] urls)
    {
        var requests = new List<UnityWebRequest>();
        var sprites = new List<Sprite>();
        try
        {
            if (urls != null)
            {
                foreach (string url in urls)
                {
                    if (requests.Count == MaxScreenshots) break;
                    if (string.IsNullOrEmpty(url)) continue;
                    // nonReadable: the texture lives on the GPU only, halving its memory
                    UnityWebRequest req = UnityWebRequestTexture.GetTexture(url, true);
                    req.timeout = ScreenshotTimeoutSeconds;
                    requests.Add(req);
                    req.SendWebRequest();
                }
            }

            foreach (UnityWebRequest req in requests)
            {
                while (!req.isDone) await Awaitable.NextFrameAsync();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"Price Is Nice: screenshot failed to download ({req.responseCode} {req.error})");
                    continue;
                }
                Texture2D texture = DownloadHandlerTexture.GetContent(req);
                sprites.Add(Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f)));
            }
        }
        finally
        {
            foreach (UnityWebRequest req in requests) req.Dispose();
        }
        return sprites;
    }

    /// <summary>Frees the current puzzle's textures, e.g. when the date changes.</summary>
    static void Release()
    {
        if (current == null) return;
        DestroySprites(current.Games);
        current = null;
    }

    static void DestroySprites(IReadOnlyList<PriceIsNiceGame> games)
    {
        if (games == null) return;
        foreach (PriceIsNiceGame game in games) DestroySprites(game.Screenshots);
    }

    static void DestroySprites(IReadOnlyList<Sprite> sprites)
    {
        if (sprites == null) return;
        foreach (Sprite sprite in sprites)
        {
            if (sprite == null) continue;
            UnityEngine.Object.Destroy(sprite.texture);
            UnityEngine.Object.Destroy(sprite);
        }
    }

    // Older builds cached Steam's whole app list (several MB) here; the server picks the game now.
    static void RemoveOldAppList()
    {
        if (removedOldAppList) return;
        removedOldAppList = true;
        try
        {
            string path = Path.Combine(Application.persistentDataPath, "applist.json");
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Price Is Nice: couldn't remove the old app list cache ({e.Message})");
        }
    }
}
