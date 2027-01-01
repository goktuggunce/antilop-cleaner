using AntilopCleaner.App;
using AntilopCleaner.Core;
namespace AntilopCleaner.Tests;

public sealed class SelectionTests
{
    static RowViewModel Row(string id, string? app = null, int count = 3) =>
        new(new(Rules.All.Single(r => r.Id == id), Enumerable.Range(1, count).Select(i => new CleanItem($@"C:\x\{i}", i * 10, false, @"C:\x")).ToList(), app, null), () => { });

    [Fact] public void Review_rows_start_empty_and_only_checked_items_are_cleaned()
    {
        var r = Row("installers"); Assert.False(r.IsSelected); Assert.Empty(r.SelectedScan.Items);
        r.Details[1].IsSelected = true;
        Assert.Null(r.IsSelected); Assert.Equal(20, r.SelectedSize); Assert.Equal([@"C:\x\2"], r.SelectedScan.Items.Select(i => i.Path)); Assert.Equal(20, r.SelectedScan.Size);
    }
    [Fact] public void Row_checkbox_selects_and_clears_every_item()
    {
        var r = Row("installers"); r.IsSelected = true; Assert.All(r.Details, d => Assert.True(d.IsSelected)); Assert.Equal(60, r.SelectedSize);
        r.Details[0].IsSelected = false; Assert.Null(r.IsSelected); r.IsSelected = false; Assert.Equal(0, r.SelectedSize); Assert.All(r.Details, d => Assert.False(d.IsSelected));
    }
    [Fact] public void Unchecking_one_safe_item_keeps_the_rest()
    { var r = Row("temp"); Assert.True(r.IsSelected); r.Details[2].IsSelected = false; Assert.Equal(2, r.SelectedScan.Items.Count); Assert.Equal(30, r.SelectedSize); }

    [Fact] public void Items_of_an_open_app_cannot_be_selected()
    { var r = Row("steam-games", "steam"); r.IsSelected = true; r.Details[0].IsSelected = true; Assert.False(r.IsSelected); Assert.Equal(0, r.SelectedSize); }

    [Fact] public void Large_caches_clean_everything_not_just_the_listed_part()
    { var r = Row("chrome", count: 500); Assert.Equal(200, r.Details.Count); Assert.True(r.IsSelected); Assert.Equal(500, r.SelectedScan.Items.Count); }
}
