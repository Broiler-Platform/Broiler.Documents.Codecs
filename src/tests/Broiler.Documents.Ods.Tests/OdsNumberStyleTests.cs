using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Broiler.Documents.Model;
using Broiler.Documents.Model.Spreadsheets;
using Xunit;

namespace Broiler.Documents.Ods.Tests;

/// <summary>Data styles as LibreOffice writes them, read into format codes and written back.</summary>
public sealed class OdsNumberStyleTests
{
    private const string Namespaces =
        "xmlns:office='urn:oasis:names:tc:opendocument:xmlns:office:1.0' xmlns:table='urn:oasis:names:tc:opendocument:xmlns:table:1.0' " +
        "xmlns:style='urn:oasis:names:tc:opendocument:xmlns:style:1.0' xmlns:number='urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0' " +
        "xmlns:fo='urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0' xmlns:text='urn:oasis:names:tc:opendocument:xmlns:text:1.0' " +
        "xmlns:loext='urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0'";

    private const string Day = "<number:day number:style='long'/>";
    private const string Month = "<number:month number:style='long'/>";
    private const string Year = "<number:year number:style='long'/>";
    private const string Dot = "<number:text>.</number:text>";

    private static OdsReadResult Load(string styles, string cells) =>
        Assert.IsType<OdsReadResult>(new OdsDocumentCodec().Read(new MemoryStream(Encoding.UTF8.GetBytes(
            $"<office:document {Namespaces} office:mimetype='application/vnd.oasis.opendocument.spreadsheet'><office:automatic-styles>{styles}" +
            "<style:style style:name='c' style:family='table-cell' style:data-style-name='N'/></office:automatic-styles>" +
            $"<office:body><office:spreadsheet><table:table table:name='S'><table:table-row>{cells}</table:table-row></table:table></office:spreadsheet></office:body></office:document>"))));

    private static string? Read(string styles)
    {
        var elements = XElement.Parse($"<r {Namespaces}>{styles}</r>", LoadOptions.PreserveWhitespace).Elements()
            .ToDictionary(style => (string)style.Attribute(OdsNamespaces.Style + "name")!);
        return OdsNumberStyles.Read(elements["N"], elements);
    }

    [Theory]
    [InlineData("<number:number-style style:name='N'><number:number number:decimal-places='3' number:min-decimal-places='1' number:decimal-replacement='' number:min-integer-digits='0' number:grouping='true'/></number:number-style>", "#,###.0##")]
    [InlineData("<number:number-style style:name='N'><number:number number:decimal-places='2' number:decimal-replacement='' number:min-integer-digits='1'/></number:number-style>", "0.##")]
    // A sheet's standard style states no decimals.
    [InlineData("<number:number-style style:name='N'><number:number number:min-integer-digits='1'/></number:number-style>", "General")]
    [InlineData("<number:number-style style:name='N'><number:number number:decimal-places='0' number:min-integer-digits='5'/></number:number-style>", "00000")]
    [InlineData("<number:number-style style:name='N'><number:number number:decimal-places='3' number:min-decimal-places='1' number:min-integer-digits='0' number:grouping='true'/></number:number-style>", "#,###.0##")]
    [InlineData("<number:number-style style:name='N'><number:number number:decimal-places='1' number:min-integer-digits='1' number:display-factor='1000000'/><number:text> Mio</number:text></number:number-style>", "0.0,,\" Mio\"")]
    [InlineData("<number:number-style style:name='N'><number:scientific-number number:decimal-places='2' number:min-integer-digits='1' number:min-exponent-digits='2'/></number:number-style>", "0.00E+00")]
    [InlineData("<number:number-style style:name='N'><number:scientific-number number:decimal-places='1' number:min-integer-digits='1' number:min-exponent-digits='1' number:exponent-interval='3' loext:forced-exponent-sign='false'/></number:number-style>", "##0.0E-0")]
    [InlineData("<number:number-style style:name='N'><number:fraction number:min-integer-digits='0' number:min-numerator-digits='2' number:min-denominator-digits='2'/></number:number-style>", "# ??/??")]
    [InlineData("<number:number-style style:name='N'><number:fraction number:min-numerator-digits='1' number:denominator-value='8'/></number:number-style>", "?/8")]
    [InlineData("<number:percentage-style style:name='N'><number:number number:decimal-places='1' number:min-integer-digits='1'/><number:text> %</number:text></number:percentage-style>", "0.0 %")]
    [InlineData("<number:currency-style style:name='N'><number:number number:decimal-places='2' number:min-integer-digits='1' number:grouping='true'/><number:text> </number:text><number:currency-symbol number:language='de' number:country='DE'>€</number:currency-symbol></number:currency-style>", "#,##0.00 [$€-407]")]
    [InlineData("<number:currency-style style:name='N'><number:currency-symbol>CHF</number:currency-symbol><number:text> </number:text><number:number number:decimal-places='2' number:min-integer-digits='1'/></number:currency-style>", "[$CHF] 0.00")]
    [InlineData("<number:text-style style:name='N'><number:text>No. </number:text><number:text-content/></number:text-style>", "\"No. \"@")]
    [InlineData("<number:boolean-style style:name='N'><number:boolean/></number:boolean-style>", "General")]
    public void Number_Styles_Read_As_Codes(string style, string code) => AssertCode(style, code);

    [Theory]
    [InlineData("<number:date-style style:name='N'>" + Day + Dot + Month + Dot + Year + "<number:text> </number:text><number:hours number:style='long'/><number:text>:</number:text><number:minutes number:style='long'/></number:date-style>", "dd.mm.yyyy hh:mm")]
    [InlineData("<number:date-style style:name='N' number:language='de' number:country='DE'><number:day-of-week number:style='long'/><number:text>, </number:text><number:day/><number:text>. </number:text><number:month number:style='long' number:textual='true'/><number:text> </number:text>" + Year + "</number:date-style>", "[$-407]dddd, d. mmmm yyyy")]
    [InlineData("<number:date-style style:name='N'><number:day/><number:text> de </number:text><number:month number:textual='true'/></number:date-style>", "d\" de \"mmm")]
    // Automatically ordered, it is the locale's own date, whatever the order stated.
    [InlineData("<number:date-style style:name='N' number:language='de' number:country='DE' number:automatic-order='true'>" + Month + Dot + Day + Dot + Year + "</number:date-style>", "dd.mm.yyyy")]
    [InlineData("<number:date-style style:name='N' number:language='en' number:country='US' number:automatic-order='true' number:format-source='language'>" + Day + Month + "<number:year/></number:date-style>", "m/d/yy")]
    // With no locale it must not follow the machine's.
    [InlineData("<number:date-style style:name='N' number:automatic-order='true'>" + Month + "<number:text>/</number:text>" + Day + "<number:text>/</number:text>" + Year + "</number:date-style>", "mm/dd/yyyy")]
    [InlineData("<number:time-style style:name='N'><number:hours/><number:text>:</number:text><number:minutes number:style='long'/><number:text> </number:text><number:am-pm/></number:time-style>", "h:mm AM/PM")]
    [InlineData("<number:time-style style:name='N' number:truncate-on-overflow='false'><number:hours number:style='long'/><number:text>:</number:text><number:minutes number:style='long'/><number:text>:</number:text><number:seconds number:style='long'/></number:time-style>", "[hh]:mm:ss")]
    [InlineData("<number:time-style style:name='N'><number:minutes number:style='long'/><number:text>:</number:text><number:seconds number:style='long' number:decimal-places='2'/></number:time-style>", "mm:ss.00")]
    public void Date_And_Time_Styles_Read_As_Codes(string style, string code) => AssertCode(style, code);

    [Theory]
    [InlineData("value()&gt;=0", null, "#,##0.00;[Red]-#,##0.00")]
    [InlineData("value()&lt;100", null, "[<100]#,##0.00;[Red]-#,##0.00")]
    [InlineData("value()&gt;0", "value()&lt;0", "#,##0.00;0;[Red]-#,##0.00")]
    public void Mapped_Styles_Read_As_Sections(string first, string? second, string code)
    {
        const string number = "<number:number number:decimal-places='2' number:min-integer-digits='1' number:grouping='true'/>";
        string style = $"<number:number-style style:name='NP0' style:volatile='true'>{number}</number:number-style>" +
            "<number:number-style style:name='NP1' style:volatile='true'><number:number number:decimal-places='0' number:min-integer-digits='1'/></number:number-style>" +
            $"<number:number-style style:name='N'><style:text-properties fo:color='#ff0000'/><number:text>-</number:text>{number}" +
            $"<style:map style:condition='{first}' style:apply-style-name='NP0'/>" +
            (second is null ? "" : $"<style:map style:condition='{second}' style:apply-style-name='NP1'/>") + "</number:number-style>";
        AssertCode(style, code);
    }

    [Theory]
    [InlineData("<number:date-style style:name='N'><number:quarter/></number:date-style>")]
    [InlineData("<number:date-style style:name='N'><number:year number:calendar='hijri'/></number:date-style>")]
    [InlineData("<number:time-style style:name='N'><number:minutes/></number:time-style>")]
    [InlineData("<number:number-style style:name='N'><number:number number:decimal-places='2' number:decimal-replacement='--' number:min-integer-digits='1'/></number:number-style>")]
    [InlineData("<number:percentage-style style:name='N'><number:number number:decimal-places='0'/></number:percentage-style>")]
    [InlineData("<number:number-style style:name='N'><number:number number:decimal-places='0'/><style:map style:condition='value()&gt;0' style:apply-style-name='gone'/></number:number-style>")]
    public void Styles_No_Code_Can_State_Are_Refused(string style) => Assert.Null(Read(style));

    [Theory]
    [InlineData("#,##0;-#,##0;-;@")]
    [InlineData("0;;")]
    [InlineData("[Blue][>=1000]0.0,\" k\";[=0]\"none\";0")]
    [InlineData("\"a\"\\\"\"b\"0")]
    [InlineData("General;[Red]-General")]
    [InlineData("yyyy-mm-dd hh:mm:ss")]
    [InlineData("0000 0000")]
    public void Codes_Survive_A_Round_Trip_Or_Are_Refused(string code)
    {
        var written = OdsNumberStyles.Write(code, "N");
        if (code == "0000 0000")
        {
            Assert.Null(written);
            return;
        }
        Assert.NotNull(written);
        Assert.Equal(code, OdsNumberStyles.Read(written[^1], ByName(written)));
    }

    [Theory]
    [InlineData("_-* #,##0")]
    [InlineData("0?")]
    [InlineData("[DBNum1]0")]
    [InlineData("0;0;0;0;0")]
    [InlineData("\"open")]
    [InlineData("[open")]
    [InlineData("0;@")]
    [InlineData("yyyy 0")]
    [InlineData("[$-F800]dddd")]
    [InlineData("\\")]
    public void Codes_Odf_Cannot_State_Are_Refused(string code) => Assert.Null(OdsNumberStyles.Write(code, "N"));

    [Theory]
    [InlineData("d. mmm", true)]
    [InlineData("mmmm", true)]
    [InlineData("hh:mm:ss", false)]
    [InlineData("[hh]:mm", false)]
    [InlineData("0\" days\"", false)]
    [InlineData("[Red]0", false)]
    [InlineData("General", false)]
    [InlineData(null, false)]
    public void Only_Codes_With_A_Day_Month_Or_Year_Are_Dates(string? code, bool isDate) =>
        Assert.Equal(isDate, OdsNumberStyles.IsDate(code));

    [Fact]
    public void Cells_Take_Codes_Times_And_The_Standard_Format()
    {
        const string time = "<number:time-style style:name='N'><number:hours number:style='long'/><number:text>:</number:text><number:minutes number:style='long'/></number:time-style>";
        var result = Load(time, "<table:table-cell table:style-name='c' office:value-type='time' office:time-value='PT18H30M00S'><text:p>18:30</text:p></table:table-cell>" +
            "<table:table-cell office:value-type='time' office:time-value='PT36H00M00S'/>");
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        var cells = result.Workbook.Sheets[0];
        Assert.Equal((18.5 / 24, "hh:mm", "18:30"), (cells[0, 0]!.Value.Number, cells[0, 0]!.NumberFormat, cells[0, 0]!.CachedText));
        Assert.Equal((1.5, "hh:mm:ss", "12:00:00"), (cells[0, 1]!.Value.Number, cells[0, 1]!.NumberFormat, cells[0, 1]!.CachedText));

        result = Load("<number:number-style style:name='N'><number:number number:min-integer-digits='1'/></number:number-style>",
            "<table:table-cell table:style-name='c' office:value-type='float' office:value='1.5'><text:p>1.5</text:p></table:table-cell>");
        Assert.Equal(DocumentResultStatus.Success, result.Status);
        Assert.Null(result.Workbook.Sheets[0][0, 0]!.NumberFormat);
    }

    [Theory]
    [InlineData(1234.5, "#,##0.00 [$€-407];[Red]-#,##0.00 [$€-407]")]
    [InlineData(45000.25, "[$-407]dddd, d. mmmm yyyy hh:mm")]
    [InlineData(30.5, "d. mmm yyyy")]
    [InlineData(0.75, "h:mm AM/PM")]
    public void A_Workbook_Keeps_Its_Value_And_Code(double value, string code)
    {
        var codec = new OdsDocumentCodec();
        var workbook = new SpreadsheetWorkbook([new SpreadsheetWorksheet("S", [new SpreadsheetRow(0,
            [new(new CellAddress(0, 0), CellValue.FromNumber(value), numberFormat: code)])])]);
        using var stream = new MemoryStream();
        Assert.Equal(DocumentResultStatus.Success, codec.Write(workbook.ToRichTextDocument(), stream).Status);
        stream.Position = 0;
        var cell = Assert.IsType<OdsReadResult>(codec.Read(stream)).Workbook.Sheets[0][0, 0]!;
        Assert.Equal((value, code), (cell.Value.Number, cell.NumberFormat));
    }

    /// <summary>The style reads as the code, and the code written reads as itself.</summary>
    private static void AssertCode(string styles, string code)
    {
        Assert.Equal(code, Read(styles));
        var written = OdsNumberStyles.Write(code, "N");
        Assert.NotNull(written);
        Assert.Equal(code, OdsNumberStyles.Read(written[^1], ByName(written)));
    }

    private static Dictionary<string, XElement> ByName(IReadOnlyList<XElement> styles) =>
        styles.ToDictionary(style => (string)style.Attribute(OdsNamespaces.Style + "name")!, StringComparer.Ordinal);
}
