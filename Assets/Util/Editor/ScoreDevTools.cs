using UnityEditor;
using UnityEngine;

/// <summary>Editor-only development tools for the score layer. Not included in builds.</summary>
static class ScoreDevTools
{
    [MenuItem("GamesHub/Reset Played State")]
    static void ResetPlayedState()
    {
        bool ok = EditorUtility.DisplayDialog(
            "Reset Played State",
            "Forget every game's played state on this machine?\n\n" +
            "Clears the attempt marks, queued scores (they are deleted, not sent) and guest scores. " +
            "Your login is kept.\n\n" +
            "Scores already on the server still count. Delete those in the database.",
            "Reset", "Cancel");
        if (!ok) return;

        DevCommands.ResetPlayedState(); // the in-game dev menu (~) runs the same command
    }
}
