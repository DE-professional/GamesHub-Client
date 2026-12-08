using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Util;

/// <summary>
/// Price Is Nice: guess whether each of today's Steam games costs more or less than the price
/// shown. A day is <see cref="PuzzleService.PriceIsNiceGamesPerDay"/> games in a row, sharing one
/// pool of <see cref="MaxTries"/> guesses. After a correct guess the real price is revealed and the
/// player moves on with "Next game"; running out of guesses ends the day, keeping the points for
/// the games already solved.
/// </summary>
/// <remarks>
/// The games are picked by the server (the same for every player); <see cref="PriceIsNiceLoader"/>
/// fetches them and their screenshots, and the main menu starts that in advance.
/// </remarks>
public class GameManager : MonoBehaviour
{
    public static event Action<double> OnApproxUpdated;

    // Broadcasts (remainingGuesses)
    public static event Action<int> OnGuessesChanged;

    // Game over notifications
    public static event Action<bool> OnGameOver;

    const int MaxTries = 3; // shared by all of the day's games

    [SerializeField] private Button StartButton;
    [SerializeField] private TextMeshProUGUI loadingText;
    [SerializeField] private ImageCarousel _imageCarousel;
    [SerializeField] private TextMeshProUGUI gameDescription;
    [SerializeField] private TextMeshProUGUI gameName;
    [Tooltip("How far off the shown price may be, per guess: index 0 is the last guess")]
    [SerializeField] List<Double> difficultyList;
    [SerializeField] private GameObject priceIsNiceWrapper;
    public Timer timer;
    [Header("State Data")]
    [SerializeField] private double actualPrice;
    [SerializeField] private double approxPrice;
    [SerializeField] private int triesRemaining;
    private bool isGameOver;
    private bool isRevealing; // showing a solved game's price, waiting for "Next game"

    [SerializeField] private TextMeshProUGUI promptText;
    private const string PromptText = "Is it higher or lower than";
    [SerializeField] private GameObject winWrapper;

    private PriceIsNicePuzzle puzzle;
    private int gameIndex;   // which of the day's games is being guessed
    private int solvedCount; // games guessed correctly so far
    private string date;

    // The result panel doubles as the between-games reveal; these are its parts
    private TextMeshProUGUI resultTitle, resultGame, resultScore;
    private string winTitle;          // the panel's title as designed ("Nice work.")
    private GameObject returnButton;  // shown only on the final screen
    private Button nextGameButton;    // made at runtime from the return button, so it shares its look

    private PriceIsNiceGame CurrentGame => puzzle.Games[gameIndex];
    private int GameCount => puzzle.Games.Count;

    private void Awake()
    {
        StartButton.onClick.AddListener(StartGame);
        resultTitle = winWrapper.transform.GetChild(0).GetComponent<TextMeshProUGUI>();
        resultGame = winWrapper.transform.GetChild(1).GetComponent<TextMeshProUGUI>();
        resultScore = winWrapper.transform.GetChild(2).GetComponent<TextMeshProUGUI>();
        winTitle = resultTitle.text;
        returnButton = winWrapper.GetComponentInChildren<ReturnToMenuButton>(true).gameObject;
    }

    private void OnDestroy()
    {
        OnGameOver -= GameOver;
        StartButton.onClick.RemoveAllListeners();
    }

    private async void Start()
    {
        date = DailyPuzzle.RealTodayUtc(); // the server only serves today's games, even with a dev-menu date set
        triesRemaining = MaxTries;
        loadingText.gameObject.SetActive(true);

        // Usually already loaded by the main menu; otherwise this starts the load and waits.
        PriceIsNicePuzzle loaded = await PriceIsNiceLoader.WaitAsync(date);
        if (this == null) return; // left the scene while loading

        if (loaded == null)
        {
            loadingText.text = "Couldn't load today's games.\nCheck your connection, then go back and try again.";
            return;
        }

        puzzle = loaded;
        ShowGame(0);
        loadingText.gameObject.SetActive(false);
        StartButton.gameObject.SetActive(true);
    }

    // Puts game `index` on screen with a fresh shown price
    private void ShowGame(int index)
    {
        gameIndex = index;
        actualPrice = CurrentGame.ActualPrice;
        approxPrice = Math.Round(GetApproxPrice(actualPrice), 2);

        _imageCarousel.SetSprites(CurrentGame.Screenshots);
        gameDescription.text = CurrentGame.ShortDescription;
        gameName.text = CurrentGame.Name;
        promptText.SetText($"Game {index + 1} of {GameCount}: {PromptText}");
    }

    private void StartGame()
    {
        isGameOver = false;
        StartButton.gameObject.SetActive(false);
        _imageCarousel.gameObject.SetActive(true);
        priceIsNiceWrapper.SetActive(true);
        OnGuessesChanged?.Invoke(triesRemaining);
        OnApproxUpdated?.Invoke(approxPrice);
        OnGameOver += GameOver;
        timer.StartTimer();
        Services.Scores.MarkAttemptStarted(GameIds.PriceIsNice, date);
    }

    // A game was solved and another follows: show its price, pause the clock, wait for "Next game"
    private void RevealSolvedGame()
    {
        isRevealing = true;
        timer.StopTimer(); // paused, not reset: StartTimer resumes it

        _imageCarousel.gameObject.SetActive(false);
        priceIsNiceWrapper.SetActive(false);

        resultTitle.SetText("Correct!");
        resultGame.text = PriceLine(CurrentGame);
        resultScore.text = $"<color={PriceIsNiceRetroUI.LabelColor}>GAME {gameIndex + 1} OF {GameCount} SOLVED</color>";

        returnButton.SetActive(false);
        GetNextGameButton().gameObject.SetActive(true);
        winWrapper.SetActive(true);
    }

    private async void NextGame()
    {
        if (!isRevealing) return;
        isRevealing = false;
        winWrapper.SetActive(false);

        // The later games' screenshots download in the background and are usually in by now;
        // if not, wait here with the clock still paused
        PriceIsNiceGame next = puzzle.Games[gameIndex + 1];
        if (!next.ScreenshotsLoaded)
        {
            loadingText.text = "Loading the next game\u2026";
            loadingText.gameObject.SetActive(true);
            try
            {
                await PriceIsNiceLoader.WaitForScreenshotsAsync(next);
            }
            catch (OperationCanceledException)
            {
                return; // Play mode ended
            }
            if (this == null) return; // left the scene while waiting
            loadingText.gameObject.SetActive(false);
        }

        ShowGame(gameIndex + 1);
        _imageCarousel.gameObject.SetActive(true);
        priceIsNiceWrapper.SetActive(true);
        OnApproxUpdated?.Invoke(approxPrice);
        timer.StartTimer();
    }

    // The return-to-menu button, copied once: same retro look, but it moves on instead of leaving
    private Button GetNextGameButton()
    {
        if (nextGameButton != null) return nextGameButton;

        // Copied while inactive, so the copy's ReturnToMenuButton is removed before its Awake can
        // hook up the scene change
        bool wasActive = returnButton.activeSelf;
        returnButton.SetActive(false);
        GameObject copy = Instantiate(returnButton, returnButton.transform.parent);
        returnButton.SetActive(wasActive);

        copy.name = "NextGameButton";
        DestroyImmediate(copy.GetComponent<ReturnToMenuButton>());
        copy.transform.SetSiblingIndex(returnButton.transform.GetSiblingIndex());
        copy.GetComponentInChildren<TMP_Text>(true).text = "NEXT GAME";

        nextGameButton = copy.GetComponent<Button>();
        nextGameButton.onClick.RemoveAllListeners(); // drops listeners set in the Inspector, if any
        nextGameButton.onClick.AddListener(NextGame);
        return nextGameButton;
    }

    private void GameOver(bool isWin)
    {
        float timeTaken = timer.StopTimer();

        resultGame.text = PriceLine(CurrentGame);
        _imageCarousel.gameObject.SetActive(false);
        priceIsNiceWrapper.SetActive(false);

        // Partial credit: running out of guesses keeps the points for the games already solved
        int score = ScoreFormulas.PriceIsNice(solvedCount, GameCount, triesRemaining, MaxTries, timeTaken);
        if (isWin)
        {
            resultTitle.SetText(winTitle);
            resultScore.text = $"SCORE  <color={PriceIsNiceRetroUI.ValueColor}>{score}</color>";
        }
        else if (solvedCount > 0)
        {
            resultTitle.SetText("Out of guesses.");
            resultScore.text = $"<color={PriceIsNiceRetroUI.LabelColor}>SOLVED {solvedCount} OF {GameCount}</color>\n" +
                               $"SCORE  <color={PriceIsNiceRetroUI.ValueColor}>{score}</color>";
        }
        else
        {
            resultTitle.SetText("Not this time.");
            resultScore.SetText("");
        }
        SubmitScore(score);

        if (nextGameButton != null) nextGameButton.gameObject.SetActive(false);
        returnButton.SetActive(true);
        winWrapper.SetActive(true);
    }

    private static string PriceLine(PriceIsNiceGame game) =>
        $"{game.Name} sells for\n<b><size=300%><color={PriceIsNiceRetroUI.HighlightColor}>{game.PriceFormatted}</color></size></b>";

    // Saves the day's score: on the server when logged in, on the device for a guest.
    async void SubmitScore(int score)
    {
        SubmitResult result = await Services.Scores.SubmitAsync(GameIds.PriceIsNice, date, score);
        Debug.Log($"PriceIsNice score {score} for {date}: {result}");
    }

    public void GuessHigher()
    {
        EvaluateGuess(actualPrice > approxPrice);
    }

    public void GuessLower()
    {
        EvaluateGuess(actualPrice < approxPrice);
    }

    public void EvaluateGuess(bool isCorrect)
    {
        if (isGameOver || isRevealing) return;

        if (isCorrect)
        {
            solvedCount++;
            if (gameIndex < GameCount - 1)
            {
                RevealSolvedGame();
                return;
            }
            isGameOver = true;
            OnGameOver?.Invoke(true); // Solved every game!
        }
        else
        {
            triesRemaining--;
            OnGuessesChanged?.Invoke(triesRemaining);
            if (triesRemaining <= 0)
            {
                isGameOver = true; // Reveal real value
                OnGameOver?.Invoke(false); // Out of guesses
            }
            else
            {
                approxPrice = Math.Round(GetApproxPrice(actualPrice), 2);
                OnApproxUpdated?.Invoke(approxPrice);
            }
        }
    }

    // A random wrong price, closer to the real one the fewer guesses are left (the pool is shared,
    // so later games start closer if guesses were spent earlier). Deliberately not seeded: only
    // the games themselves have to be the same for everyone.
    private double GetApproxPrice(double actualPrice)
    {
        var rand = new System.Random();
        // e.g. actual price 4.99, factor 2.5: shown price between 1.996 and 12.475,
        // and at least 5% (0.2495) away from the real price
        var maxPrice = actualPrice * difficultyList[triesRemaining - 1];
        var minPrice = actualPrice / difficultyList[triesRemaining - 1];
        var minDifference = actualPrice * 0.05;
        double appx;
        do
        {
            appx = rand.NextDouble() * (maxPrice - minPrice) + minPrice;
        } while (Math.Abs(appx - actualPrice) < minDifference);

        return appx;
    }
}
