using System.Text;
using ZeissMeasurementTracking.Infrastructure.Calypso;

namespace ZeissMeasurementTracking.Infrastructure.Tests.CalypsoTests;

public class CalypsoEventFileParserTests
{
    private static readonly CalypsoEventFileParser Parser = new(new CalypsoLineFormatOptions());

    [Fact]
    public void Parses_ConfirmedZarasSample()
    {
        var result = Parser.Parse("12345600000000000000z01012600000001\t10:33:41\t192161");

        var record = Assert.Single(result.Records);
        Assert.Empty(result.Errors);
        Assert.Equal("12345600000000000000z01012600000001", record.DmcId);   // szöveg marad, nem szám
        Assert.Equal(new TimeOnly(10, 33, 41), record.Time);
        Assert.Equal("192161", record.MachineId);
    }

    [Fact]
    public void KeepsLeadingZeros_AndHandlesCrLfAndUtf8Bom()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("0001234\t07:05:00\t007\r\n\r\n")).ToArray();
        var record = Assert.Single(Parser.Parse(bytes).Records);
        Assert.Equal("0001234", record.DmcId);
        Assert.Equal("007", record.MachineId);
    }

    [Theory]
    [InlineData("DMC\t10:33\t192161", "Érvénytelen időpont")]          // HH:mm:ss kötelező
    [InlineData("DMC\t25:00:00\t192161", "Érvénytelen időpont")]
    [InlineData("DMC\t10:33:41", "3 mező várt")]                        // félig kiírt sor
    [InlineData("DMC 10:33:41 192161", "3 mező várt")]                  // rossz elválasztó
    [InlineData("\t10:33:41\t192161", "Üres DMC")]
    public void ReportsInvalidLines(string line, string expectedMessagePart)
    {
        var result = Parser.Parse(line);
        Assert.Empty(result.Records);
        Assert.Contains(expectedMessagePart, Assert.Single(result.Errors).Message);
    }

    [Fact]
    public void EmptyContent_IsEmptyResult() => Assert.True(Parser.Parse("\r\n  \n").IsEmpty);

    [Fact]
    public void Format_IsConfigurable()
    {
        var parser = new CalypsoEventFileParser(new CalypsoLineFormatOptions
        {
            Delimiter = ";",
            TimeFormats = ["HH:mm:ss", "H:mm:ss"],
            MachineFieldIndex = 0,
            DmcFieldIndex = 1,
            TimeFieldIndex = 2
        });

        var record = Assert.Single(parser.Parse("192161;DMC-X;7:05:09").Records);
        Assert.Equal(("DMC-X", "192161", new TimeOnly(7, 5, 9)), (record.DmcId, record.MachineId, record.Time));
    }

    [Fact]
    public void MultipleLines_AreSeparateEvents_WithLineNumbers()
    {
        var result = Parser.Parse("A\t10:00:00\t1\nBAD\nB\t10:05:00\t1\n");
        Assert.Equal(["A", "B"], result.Records.Select(r => r.DmcId));
        Assert.Equal(2, Assert.Single(result.Errors).LineNumber);
    }
}
