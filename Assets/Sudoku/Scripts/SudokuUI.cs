using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;
using Util;

public class SudokuUI : MonoBehaviour
{
    public SudokuBoard board;
    public GameObject cellPrefab;
    public Transform boardContainer;
    public GameObject winPopup;
    public TMP_Text mistakesLabel;
    public TMP_Text timerLabel;
    public TMP_Text notesButtonLabel;
    public TMP_Text winPopupText;

    private CellView[,] cellViews = new CellView[9, 9];
    private CellView selectedCell;
    private int selectedRow = -1;
    private int selectedCol = -1;
    private int mistakes = 0;
    private float timer = 0;
    private bool notesMode = false;
    private string date;
    private bool solved;
    public SudokuGenerator sudokuGenerator;

    [Header("Arrow keys")]
    [Tooltip("Seconds an arrow key is held before the selection starts repeating.")]
    public float arrowRepeatDelay = 0.4f;
    [Tooltip("Seconds between moves while an arrow key stays held.")]
    public float arrowRepeatInterval = 0.08f;

    private int heldArrow = -1; // index into Arrows, or -1
    private float nextArrowRepeat;

    /// <summary>Raised for each cell as the grid is built, after it's set up (SudokuRetroUI colors it).</summary>
    public event Action<CellView> CellCreated;
    /// <summary>Raised when notes mode is toggled, with the new state.</summary>
    public event Action<bool> NotesModeChanged;
    
    void Start()
    {
        date = DailyPuzzle.TodayUtc();
        Services.Scores.MarkAttemptStarted(GameIds.Sudoku, date);
        sudokuGenerator = new SudokuGenerator(date);
        int[,] answer = sudokuGenerator.sudokuAnswerGenerator();
        int[,] starting = sudokuGenerator.sudokuPuzzleGenerator(answer, 40);

        board.LoadPuzzle(answer, starting);
        BuildGrid();
    }

    void BuildGrid()
    {
        for (int r = 0; r < 9; r++)
        {
            for (int c = 0; c < 9; c++)
            {
                GameObject obj = Instantiate(cellPrefab, boardContainer);
                CellView view = obj.GetComponent<CellView>();

                SudokuCell data = board.cells[r, c];
                view.Setup(r, c, data.value, data.isSolved, OnCellClicked);

                cellViews[r, c] = view;
                CellCreated?.Invoke(view);
            }
        }
    }

    void OnCellClicked(int row, int col)
    {
        selectedRow = row;
        selectedCol = col;

        selectedCell = cellViews[selectedRow, selectedCol];
        int selectedValue = board.GetSelectedValue(selectedRow, selectedCol);

        HighlightSimilarCells(selectedValue);
    }

    void Update()
    {
        if (!solved) timer += Time.deltaTime;
        int timeInSeconds = Mathf.FloorToInt(timer);
        timerLabel.text = $"{timeInSeconds / 60}:{timeInSeconds % 60:00}";

        if (Keyboard.current == null || solved) return;

        HandleArrowKeys();
        if (selectedRow < 0 || selectedCol < 0) return;

        for (int i = 1; i <= 9; i++)
        {
            Key numKey = Key.Digit1 + (i - 1);
            Key padKey = Key.Numpad1 + (i - 1);

            if (Keyboard.current[numKey].wasPressedThisFrame || Keyboard.current[padKey].wasPressedThisFrame)
            {
                EnterNumber(i);
            }
        }
    }

    static readonly (Key key, int dRow, int dCol)[] Arrows =
    {
        (Key.UpArrow, -1, 0), (Key.DownArrow, 1, 0), (Key.LeftArrow, 0, -1), (Key.RightArrow, 0, 1),
    };

    // Moves the selection one cell per arrow press, then keeps moving while the key is held.
    // The most recently pressed arrow wins; releasing it stops the repeat.
    void HandleArrowKeys()
    {
        Keyboard kb = Keyboard.current;

        for (int i = 0; i < Arrows.Length; i++)
        {
            if (!kb[Arrows[i].key].wasPressedThisFrame) continue;
            heldArrow = i;
            nextArrowRepeat = Time.unscaledTime + arrowRepeatDelay;
            MoveSelection(Arrows[i].dRow, Arrows[i].dCol);
            return;
        }

        if (heldArrow < 0) return;
        if (!kb[Arrows[heldArrow].key].isPressed)
        {
            heldArrow = -1;
            return;
        }
        if (Time.unscaledTime >= nextArrowRepeat)
        {
            nextArrowRepeat = Time.unscaledTime + arrowRepeatInterval;
            MoveSelection(Arrows[heldArrow].dRow, Arrows[heldArrow].dCol);
        }
    }

    // Stops at the board's edges. With nothing selected yet, selects the top-left cell.
    void MoveSelection(int dRow, int dCol)
    {
        if (selectedRow < 0 || selectedCol < 0)
        {
            OnCellClicked(0, 0);
            return;
        }

        int row = Mathf.Clamp(selectedRow + dRow, 0, 8);
        int col = Mathf.Clamp(selectedCol + dCol, 0, 8);
        if (row != selectedRow || col != selectedCol) OnCellClicked(row, col);
    }

    void EnterNumber(int number)
    {
        if (board.GetSelectedValue(selectedRow, selectedCol) != 0)
            return;

        SudokuCell cell = board.cells[selectedRow, selectedCol];

        if(notesMode)
        {
            if (number == 0) 
            {
                cell.ClearNotes();
            }
            else
            {
                cell.ToggleNote(number);
            }

            cellViews[selectedRow, selectedCol].SetNotes(cell.notes);
        }
        else
        {
            bool success = board.TrySetValue(selectedRow, selectedCol, number);
            if (success)
            {
                cellViews[selectedRow, selectedCol].SetValue(number);
                cellViews[selectedRow, selectedCol].SetNotes(null);
                HighlightSimilarCells(number);

                if (board.IsBoardComplete())
                {
                    ShowWinPopup();
                }
            }
            else
            {
                mistakesLabel.text = (mistakes += 1).ToString();
            }
        }
    }

    void HighlightSimilarCells(int selectedValue)
    {
        for (int loopRow = 0; loopRow < 9; loopRow++)
        {
            for (int loopCol = 0; loopCol < 9; loopCol++)
            {
                if (board.GetSelectedValue(loopRow, loopCol) == selectedValue && selectedValue != 0)
                    cellViews[loopRow,loopCol].SetHighlight(false, true);
                else
                    cellViews[loopRow,loopCol].SetHighlight(false, false);
            }
        }

        selectedCell.SetHighlight(true,true);
    }

    public void ToggleNotesMode()
    {
        notesMode = !notesMode;
        notesButtonLabel.text = notesMode ? "Notes: On" : "Notes: Off";
        NotesModeChanged?.Invoke(notesMode);
    }

    void ShowWinPopup()
    {   
        solved = true;
        int score = ScoreFormulas.Sudoku(timer, mistakes);
        winPopupText.text = $"Score: {score}";
        winPopup.SetActive(true);
        SubmitScore(score);
    }

    // Saves the day's score: on the server when logged in, on the device for a guest.
    async void SubmitScore(int score)
    {
        SubmitResult result = await Services.Scores.SubmitAsync(GameIds.Sudoku, date, score);
        Debug.Log($"Sudoku score {score} for {date}: {result}");
    }
}