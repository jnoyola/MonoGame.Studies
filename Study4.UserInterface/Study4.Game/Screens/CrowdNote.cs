using Study4.Game.UI;

namespace Study4.Game.Screens;

/// <summary>
/// Says that the crowd over the game is a performance test, what it does now, and which keys change it.
/// </summary>
public sealed class CrowdNote : SafeZone
{
    private static readonly string[] Does =
    [
        "All of them move, and their health changes: nameplates in a battle",
        "They stay put, and their health changes: a raid's frames",
        "Nothing changes: a menu left open",
    ];

    public CrowdNote(Crowd crowd, GameControls controls)
    {
        this.Bind(() => crowd.Count > 0, (note, on) => note.Visible = on);
        Children.Add(new Column
        {
            Anchor = Anchors.Center, Look = t => t.Panel, Padding = (34f, 24f), Gap = 8f, Align = Align.Center,
            Children =
            {
                new Label("PERFORMANCE TEST", t => t.Caption) { Color = t => t.Accent },
                new Label("", t => t.Heading).Bind(() => crowd.Count, (l, count) => l.Set(count, after: " unit frames")),
                new Label("").Bind(() => crowd.Motion, (l, motion) => l.Text = Does[(int)motion]),
                new Row
                {
                    Gap = 30f, Padding = new Edges(0f, 8f, 0f, 0f),
                    Children = { Prompt(controls, controls.Crowd, "How many"), Prompt(controls, controls.CrowdMotion, "What they do") },
                },
            },
        });
    }

    private static Row Prompt(GameControls controls, int action, string does) => new()
    {
        Gap = 10f, Children = { new KeyPrompt(controls.Store, action), new Label(does, t => t.Strong) },
    };
}
