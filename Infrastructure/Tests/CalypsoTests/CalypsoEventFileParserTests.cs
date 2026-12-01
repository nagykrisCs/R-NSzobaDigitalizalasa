using System.Text;
using ZeissMeasurementTracking.Domain.Enums;
using ZeissMeasurementTracking.Infrastructure.Calypso;

namespace ZeissMeasurementTracking.Infrastructure.Tests.CalypsoTests;

public class CalypsoEventFileParserTests
{
    private const string Dmc = "12345600000000000000z01012600000001";   // fiktív, a valós DMC felépítésével
    private static readonly CalypsoEventFileParser Parser = new(new CalypsoLineFormatOptions());

    /// <summary>A kapott valós minták pontos bájtjai (szóközök, záró szóközök, CRLF) – a DMC a fájlnévből jön.</summary>
    private const string RealStartContent = "14:33:51                192161                   \r\n";
    private const string RealEndContent = "14:39:51                192161                    \r\n";

    [Fact]
    public void Parses_ConfirmedFormat_DmcFromFileName()
    {
        var start = Assert.Single(Parser.Parse(Encoding.ASCII.GetBytes(RealStartContent), Dmc).Records);
        var end = Assert.Single(Parser.Parse(Encoding.ASCII.GetBytes(RealEndContent), Dmc).Records);

        Assert.Equal(Dmc, start.DmcId);
        Assert.Equal(new TimeOnly(14, 33, 51), start.Time);
        Assert.Equal("192161", start.MachineId);              // szöveg marad
        Assert.Equal(new TimeOnly(14, 39, 51), end.Time);
    }

    [Fact]
    public void AcceptsTabsOrAnyAmountOfSpaces_AndUtf8Bom()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("07:05:00\t \t007   \r\n\r\n")).ToArray();
        var record = Assert.Single(Parser.Parse(bytes, "0001234").Records);
        Assert.Equal("0001234", record.DmcId);
        Assert.Equal("007", record.MachineId);
    }

    [Theory]
    [InlineData("14:33          192161", "Érvénytelen időpont")]      // HH:mm:ss kötelező
    [InlineData("25:00:00       192161", "Érvénytelen időpont")]
    [InlineData("14:33:51", "2 mező várt")]                          // félig kiírt sor
    [InlineData("14:33:51   192161   extra", "2 mező várt")]
    public void ReportsInvalidLines(string line, string expectedMessagePart)
    {
        var result = Parser.Parse(line, Dmc);
        Assert.Empty(result.Records);
        Assert.Contains(expectedMessagePart, Assert.Single(result.Errors).Message);
    }

    [Fact]
    public void MissingDmc_IsAnError()
    {
        var result = Parser.Parse(RealStartContent, dmcFromFileName: null);
        Assert.Contains("fájlnévből", Assert.Single(result.Errors).Message);
    }

    [Fact]
    public void EmptyContent_IsEmptyResult() => Assert.True(Parser.Parse("\r\n  \n", Dmc).IsEmpty);

    [Fact]
    public void LegacyFormat_DmcInContent_TabSeparated_StillSupported()
    {
        var legacy = new CalypsoEventFileParser(new CalypsoLineFormatOptions
        {
            Delimiter = "\t", DmcFieldIndex = 0, TimeFieldIndex = 1, MachineFieldIndex = 2, ExpectedFieldCount = 3
        });

        var record = Assert.Single(legacy.Parse($"{Dmc}\t10:33:41\t192161").Records);
        Assert.Equal((Dmc, "192161", new TimeOnly(10, 33, 41)), (record.DmcId, record.MachineId, record.Time));
    }
}

public class CalypsoFileNameTests
{
    private const string Dmc = "12345600000000000000z01012600000001";
    private static readonly CalypsoMonitorOptions Options = new();

    [Theory]
    [InlineData(Dmc + "start.txt", MeasurementEventType.Start)]
    [InlineData(Dmc + "end.txt", MeasurementEventType.End)]
    [InlineData(Dmc + "START.TXT", MeasurementEventType.Start)]          // kis/nagybetű nem számít
    public void Classifies_DmcFileNames(string fileName, MeasurementEventType expected)
    {
        var result = Options.Classify(fileName);
        Assert.Equal(expected, result!.Value.Type);
        Assert.Equal(Dmc, result.Value.DmcId);
    }

    [Theory]
    [InlineData("start.txt")]           // nincs DMC
    [InlineData("end.txt")]
    [InlineData(Dmc + "start.csv")]
    [InlineData("notes.txt")]
    public void IgnoresOtherFiles(string fileName) => Assert.Null(Options.Classify(fileName));

    [Fact]
    public void LegacyMode_UsesFixedFileNames()
    {
        var legacy = new CalypsoMonitorOptions { DmcInFileName = false, StartFileSuffix = "START.txt", EndFileSuffix = "ZARAS.txt" };
        Assert.Equal(MeasurementEventType.End, legacy.Classify("zaras.txt")!.Value.Type);
        Assert.Null(legacy.Classify("zaras.txt")!.Value.DmcId);
        Assert.Null(legacy.Classify(Dmc + "START.txt"));
    }

    [Fact]
    public void FileNameFor_RoundTrips()
    {
        Assert.Equal(Dmc + "start.txt", Options.FileNameFor(MeasurementEventType.Start, Dmc));
        Assert.Equal(Dmc, Options.Classify(Options.FileNameFor(MeasurementEventType.End, Dmc))!.Value.DmcId);
    }
}
