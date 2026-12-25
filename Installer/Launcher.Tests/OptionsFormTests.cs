using System.Windows.Forms;
using Reborn.Launcher.Core;
using Reborn.Launcher.UI;
using Xunit;

public class OptionsFormTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "reborn-options-test-" + Guid.NewGuid().ToString("N"));
    public OptionsFormTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    void WithForm(LauncherSettings settings, Action<OptionsForm, ComboBox> check)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new OptionsForm(new Installation(_root), settings);
                check(form, form.Controls.OfType<ComboBox>().First());
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Fact]
    public void UpdateChoiceSaysWhatPlayersGet() => WithForm(new LauncherSettings(), (form, updates) =>
    {
        Assert.Equal(["Released versions (recommended)", "Early test builds too"], updates.Items.Cast<string>());
        Assert.Equal(0, updates.SelectedIndex);
        var label = form.Controls.OfType<Label>().Single(l => l.Text == "Which updates");
        Assert.True(label.Right < updates.Left);
    });

    /// <summary>The words changed after rc12, the saved values did not.</summary>
    [Theory]
    [InlineData("{}", 0)]
    [InlineData("""{"Channel":"Stable"}""", 0)]
    [InlineData("""{"Channel":"PreRelease"}""", 1)]
    public void SavedChoicesStay(string json, int selected)
    {
        File.WriteAllText(Path.Combine(_root, LauncherSettings.FileName), json);
        var settings = LauncherSettings.Load(_root);
        WithForm(settings, (_, updates) => Assert.Equal(selected, updates.SelectedIndex));
        settings.Save(_root);
        Assert.Contains(selected == 1 ? "\"Channel\": \"PreRelease\"" : "\"Channel\": \"Stable\"", File.ReadAllText(Path.Combine(_root, LauncherSettings.FileName)));
    }
}
