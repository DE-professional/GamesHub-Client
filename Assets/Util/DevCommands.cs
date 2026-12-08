using UnityEngine;

/// <summary>
/// Development commands shared by the Editor's <c>GamesHub</c> menu and the in-game <see cref="DevMenu"/>.
/// </summary>
public static class DevCommands
{
    /// <summary>
    /// Forgets every game's played state on this device (see <see cref="ScoreService.ResetLocalPlayedState"/>)
    /// and, if the main menu is open, un-greys its played slots right away. Doesn't ask for confirmation.
    /// </summary>
    public static void ResetPlayedState()
    {
        ScoreService.ResetLocalPlayedState();

        MainMenu menu = Object.FindAnyObjectByType<MainMenu>();
        if (menu != null) menu.RefreshPlayedSlots();

        Debug.Log("Played state reset on this machine. To also remove today's server scores for a test account:\n" +
                  "DELETE s FROM scores s JOIN users u ON u.id = s.user_id JOIN games g ON g.id = s.game_id\n" +
                  "WHERE u.email = 'test1@example.com' AND s.puzzle_date = UTC_DATE();  -- add AND g.slug = '...' for one game");
    }
}
