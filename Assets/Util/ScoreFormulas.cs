using System;

/// <summary>
/// Every game's score formula, in one place. Higher is always better; a loss is
/// <see cref="Loss"/> (0) and any completed game scores at least 1, so the server can tell
/// them apart.
/// </summary>
/// <remarks>
/// Changing a formula changes what scores mean: raise that game's
/// <see cref="GameId.FormulaVersion"/> in <see cref="GameIds"/> at the same time.
/// </remarks>
public static class ScoreFormulas
{
    /// <summary>The server's upper limit for a score.</summary>
    public const int MaxScore = 1_000_000;

    /// <summary>The score for a lost game.</summary>
    public const int Loss = 0;

    /// <summary>Chips left after the day's hands. Running out of chips scores 0, a loss.</summary>
    public static int Blackjack(int chipsLeft) => Math.Clamp(chipsLeft, 0, MaxScore);

    /// <summary>
    /// Price Is Nice: 5000 × (solved / games) × (1 + triesLeft / maxTries) × 90 / (90 + seconds).
    /// Solving every game on its first guess in no time scores 10000; slower play, spent guesses
    /// or fewer games solved score less. Running out of guesses keeps the points for the games
    /// solved (with no tries left); solving none is a <see cref="Loss"/>.
    /// </summary>
    /// <param name="seconds">Time spent guessing; the reveals between games don't count.</param>
    public static int PriceIsNice(int solved, int games, int triesRemaining, int maxTries, float seconds) =>
        solved <= 0
            ? Loss
            : Win(5000.0 * ((double)solved / games) * (1 + (double)triesRemaining / maxTries) * (90.0 / (90.0 + seconds)));

    /// <summary>
    /// Minesweeper win: 10000 × 120 / (120 + seconds). Two minutes scores 5000, six minutes 2500.
    /// </summary>
    public static int Minesweeper(float seconds) => Win(10000.0 * 120.0 / (120.0 + seconds));

    /// <summary>
    /// Sudoku win: 10000 × 300 / (300 + seconds + 30 × mistakes). Each mistake costs as much as
    /// 30 seconds; five minutes without mistakes scores 5000.
    /// </summary>
    public static int Sudoku(float seconds, int mistakes) =>
        Win(10000.0 * 300.0 / (300.0 + seconds + 30.0 * mistakes));

    /// <summary>
    /// Runner: the distance shown on screen. Every run counts as completed, so the minimum is 1.
    /// </summary>
    public static int Runner(int distance) => Math.Clamp(distance, 1, MaxScore);

    /// <summary>Rounds a win's raw score and keeps it within 1..<see cref="MaxScore"/>.</summary>
    static int Win(double raw) =>
        (int)Math.Clamp(Math.Round(raw, MidpointRounding.AwayFromZero), 1, MaxScore);
}
