<!-- Written by the framework's docs tool from its shared page saved.md: edit that page and write it again, not this file. -->

# What this machine saved

What a machine saved (a best score, a volume, the last name typed) is that machine's: each player's machine has its
own, and the match is the same on every machine, so the match can't read it. Keep such a value in a `[Local]` field,
which is this machine's: the match doesn't keep it, send it or check it. Read and write it in this machine's code,
which reads the match's values too.

```csharp
public partial class GameManager : SimulatedIdentity
{
    public int Score { get; private set; }
    [Local] int highScore;

    void OnEnable()                                     // no mark: plain C#, on each machine that shows the object
    {
        highScore = PlayerPrefs.GetInt("HighScore", 0);
    }

    void Update()                                       // no mark: plain C#
    {
        if (Score > highScore)
        {
            highScore = Score;
            PlayerPrefs.SetInt("HighScore", highScore);
        }
    }
}
```

- This machine's code reads the match's values (the score) and writes this machine's fields. A line that only shows,
  such as a label reading "Best: " and the best score, may read the field too.
- The match's own code never reads or writes it: comparing the score with the best score there would make each machine
  decide differently, and is refused at that line with where to write it. Put that test in this machine's code, as
  above; or, to compare as the match sends an event, in a method marked `[On<T>, Local]`, which hears it on this machine and carries
  what it needs on the event.
- Where every machine should have the value (a choice the player saved that changes the game), send it as a command
  from this machine's code: the server takes it into the match, and every machine has it from then on
  ([Commands](commands.md)).

`PlayerPrefs` holds what this machine saved.

- `OnEnable` with no mark runs on each machine as Unity shows the object, a machine that joins the match later too,
  so every player's screen has its own best score. `Update` with no mark is plain C# too.
- A line that only shows, such as `scoreText.text = "Best: " + highScore;`, may read the field.
- The simulation's own methods (`[Simulate]`, `[On<T>]`, `[Command]`) never read or write it: `if (Score > highScore)`
  in one of them is refused at that line. To compare as the match sends an event:

  ```csharp unity fragment
  [On<GameOver>, Local]
  void OnGameOver(GameOver e)                         // the match sends `new GameOver { score = Score }`
  {
      if (e.score > highScore) { highScore = e.score; PlayerPrefs.SetInt("HighScore", highScore); }
  }
  ```

  A line of a simulated method that sets only this machine's fields can be wrapped where it stands:
  `View(() => shown = Score);` runs on each machine once the tick has run there.
- Setting a field from `PlayerPrefs` on a line the simulation runs is refused, and the message names the lines to
  write: `[Local] int highScore;` and `void OnEnable() { highScore = PlayerPrefs.GetInt("HighScore", 0); }`.
