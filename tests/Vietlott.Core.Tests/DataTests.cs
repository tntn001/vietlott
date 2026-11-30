using Vietlott.Core;
using Xunit;

namespace Vietlott.Core.Tests;

public class DataTests
{
    private static string TempDir() => Path.Combine(Path.GetTempPath(), "vl-test-" + Guid.NewGuid());

    [Fact]
    public void BundledData_Loads200DrawsEach_InOrder()
    {
        var repo = new DataRepository(TempDir());
        var mega = repo.Load(GameDefinition.Mega645);
        var power = repo.Load(GameDefinition.Power655);
        Assert.Equal(200, mega.Count);
        Assert.Equal(200, power.Count);
        Assert.Equal("01396", mega.Draws[0].DrawId);
        Assert.Equal("01595", mega.Draws[^1].DrawId);
        Assert.Equal("01231", power.Draws[0].DrawId);
        Assert.Equal("01430", power.Draws[^1].DrawId);
        Assert.All(power.Draws, d => Assert.NotNull(d.Special));
        for (int i = 1; i < mega.Count; i++) Assert.True(mega.Draws[i].DrawNumber == mega.Draws[i - 1].DrawNumber + 1);
    }

    [Fact]
    public void Csv_Parses_HeaderSeparatorsAndDateFormats()
    {
        var csv = "draw_id,date,n1,n2,n3,n4,n5,n6,special\n1432;03/12/2026;1;2;3;4;5;6;7\n01433,2026-12-05,10,20,30,40,50,55,1\n";
        var list = CsvDrawIo.Parse(GameDefinition.Power655, new StringReader(csv));
        Assert.Equal(2, list.Count);
        Assert.Equal("01432", list[0].DrawId);
        Assert.Equal(new DateOnly(2026, 12, 3), list[0].Date);
        Assert.Equal(1, list[1].Special);
    }

    [Theory]
    [InlineData("1,2026-01-01,1,2,3,4,5,5")]      // trùng số
    [InlineData("1,2026-01-01,1,2,3,4,5,46")]     // ngoài dải
    [InlineData("1,2026-01-01,1,2,3,4,5")]        // thiếu cột
    [InlineData("1,2026-13-01,1,2,3,4,5,6")]      // ngày sai
    public void Csv_RejectsInvalidRows(string line)
    {
        Assert.Throws<FormatException>(() => CsvDrawIo.Parse(GameDefinition.Mega645, new StringReader(line)));
    }

    [Fact]
    public void Csv_RejectsSpecialEqualToMain()
    {
        Assert.Throws<FormatException>(() =>
            CsvDrawIo.Parse(GameDefinition.Power655, new StringReader("1,2026-01-01,1,2,3,4,5,6,6")));
    }

    [Fact]
    public void Import_MergesKeepsLatest200_AndPersists()
    {
        var dir = TempDir();
        var repo = new DataRepository(dir);
        var file = Path.Combine(dir, "in.csv");
        File.WriteAllText(file, "01596,2026-12-02,1,2,3,4,5,6\n01597,2026-12-04,7,8,9,10,11,12\n01595,2026-11-29,2,15,31,36,43,44\n");
        var res = repo.Import(GameDefinition.Mega645, file);
        Assert.Equal(2, res.Added);
        Assert.Equal(1, res.Unchanged);
        Assert.Equal(2, res.DroppedOldest);
        var ds = new DataRepository(dir).Load(GameDefinition.Mega645);
        Assert.Equal(200, ds.Count);
        Assert.Equal("01398", ds.Draws[0].DrawId);
        Assert.Equal("01597", ds.Draws[^1].DrawId);

        repo.ResetToBundled(GameDefinition.Mega645);
        Assert.Equal("01595", repo.Load(GameDefinition.Mega645).Draws[^1].DrawId);
    }
}
