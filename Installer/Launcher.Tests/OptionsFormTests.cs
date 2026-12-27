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

    [Theory]
    [InlineData("{}", false)]
    [InlineData("""{"OutfitVendors":false}""", false)]
    [InlineData("""{"OutfitVendors":"yes"}""", false)]
    [InlineData("""{"OutfitVendors":true}""", true)]
    public void OutfitShopsAreOffUnlessChosen(string json, bool on)
    {
        File.WriteAllText(new Installation(_root).Profile, json);
        WithForm(new LauncherSettings(), (form, _) =>
        {
            var box = form.Controls.OfType<CheckBox>().Single(c => c.Text == "Profession outfits in shops");
            Assert.Equal(on, box.Checked);
            Assert.True(box.Enabled);
        });
    }

    [Fact]
    public void OutfitShopsAreWrittenAndNothingElseChanges()
    {
        var install = new Installation(_root);
        File.WriteAllText(install.Profile, """{"Language":"de","HdTextures":false,"ListPort":3410,"Account":"me","Nested":{"a":[1,2]}}""");
        void Set(bool on) => WithForm(new LauncherSettings(), (form, _) =>
        {
            form.Controls.OfType<CheckBox>().Single(c => c.Text == "Profession outfits in shops").Checked = on;
            form.Save();
        });
        string untouched = File.ReadAllText(install.Profile);
        Set(false); // still off: the file stays as it is
        Assert.Equal(untouched, File.ReadAllText(install.Profile));
        Set(true);
        var p = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(install.Profile))!.AsObject();
        Assert.True(p[OptionsForm.OutfitsKey]!.GetValue<bool>());
        p.Remove(OptionsForm.OutfitsKey);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(untouched), p));
        Set(false);
        Assert.Contains("\"OutfitVendors\": false", File.ReadAllText(install.Profile));
    }

    [Fact]
    public void ARunningServerIsNamed() => Assert.Contains("next start", OptionsForm.OutfitsWhen(true));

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
