using System.IO.Compression;
using System.Text;

namespace Broiler.Documents.Docx.Tests;

/// <summary>
/// ActiveX form controls (<c>w:object</c> &gt; <c>w:control</c>): a Forms 2.0
/// check box reads as its glyph and caption, as LibreOffice draws it.
/// </summary>
public sealed class DocxActiveXTests
{
    private const string CheckBoxClassId = "{8BD21D40-EC42-11CE-9e0d-00aa006002f3}";

    [Theory]
    [InlineData("1", "☒")]
    [InlineData("0", "☐")]
    public void A_Check_Box_Control_Reads_As_Its_Glyph_And_Caption(string value, string glyph)
    {
        // tdf118169: the caption lives only in the control's persisted
        // compound file, not in document.xml.
        string body =
            "<w:p><w:r><w:object xmlns:v=\"urn:schemas-microsoft-com:vml\">" +
            "<v:shape id=\"control_shape_0\" style=\"width:195.75pt;height:58.4pt\"/>" +
            "<w:control r:id=\"rId2\" w:name=\"Check Box 1\" w:shapeid=\"control_shape_0\"/>" +
            "</w:object></w:r></w:p>";
        var parts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["word/_rels/document.xml.rels"] =
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/control\" " +
                "Target=\"activeX/activeX1.xml\"/></Relationships>",
            ["word/activeX/activeX1.xml"] =
                "<ax:ocx xmlns:ax=\"http://schemas.microsoft.com/office/2006/activeX\" " +
                "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
                "ax:classid=\"" + CheckBoxClassId + "\" ax:persistence=\"persistStorage\" r:id=\"rId1\"/>",
            ["word/activeX/_rels/activeX1.xml.rels"] =
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary\" " +
                "Target=\"activeX1.bin\"/></Relationships>",
        };
        byte[] package = DocxTestPackage.FromBody(body, parts,
            new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["word/activeX/activeX1.bin"] = CompoundFile(MorphData(value, "Yes")) });

        DocumentReadResult result = new DocxDocumentCodec().Read(new MemoryStream(package));

        Assert.Equal(glyph + " Yes", Assert.Single(result.Document.Paragraphs).Text);
        // The control's characters are a control, not text: LibreOffice's text
        // export leaves them out (tdf118169.docx).
        Assert.All(Assert.Single(result.Document.Paragraphs).Runs, run => Assert.True(run.Style.IsFormControl));
    }

    [Fact]
    public void Repeated_Controls_Reuse_Their_Admitted_Parts()
    {
        const string controlType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/control";
        const string binaryType = "http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary";
        const string packageNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
        string xml = "<ax:ocx xmlns:ax='http://schemas.microsoft.com/office/2006/activeX' " +
            "xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships' " +
            "ax:classid='" + CheckBoxClassId + "' ax:persistence='persistStorage' r:id='binary'/>";
        string firstRelationships = Relationships(Relationship("binary", binaryType, "first.bin"));
        string secondRelationships = Relationships(Relationship("binary", binaryType, "second.bin"));
        var parts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["word/_rels/document.xml.rels"] = Relationships(Relationship("first", controlType, "activeX/first.xml") +
                Relationship("second", controlType, "activeX/second.xml")),
            ["word/activeX/first.xml"] = xml,
            ["word/activeX/second.xml"] = xml,
            ["word/activeX/_rels/first.xml.rels"] = firstRelationships,
            ["word/activeX/_rels/second.xml.rels"] = secondRelationships,
        };
        byte[] first = CompoundFile(MorphData("1", "First"));
        byte[] second = CompoundFile(MorphData("0", "Second"));
        var binary = new Dictionary<string, byte[]>
        {
            ["word/activeX/first.bin"] = first,
            ["word/activeX/second.bin"] = second,
        };
        string body = string.Concat(new[] { "first", "first", "second" }.Select(id =>
            "<w:p><w:r><w:object><w:control r:id='" + id + "'/></w:object></w:r></w:p>"));
        byte[] package = DocxTestPackage.FromBody(body, parts, binary, compression: CompressionLevel.Optimal);
        long firstAllowance = first.LongLength + Encoding.UTF8.GetByteCount(xml + firstRelationships);
        long bothAllowances = firstAllowance + second.LongLength + Encoding.UTF8.GetByteCount(xml + secondRelationships);
        Assert.True(package.LongLength < firstAllowance);

        var complete = ReadWithin(bothAllowances);
        var limited = ReadWithin(firstAllowance);

        Assert.Equal(["☒ First", "☒ First", "☐ Second"], complete.Document.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.DoesNotContain(complete.Diagnostics, diagnostic => diagnostic.Code == "docx.control.limit");
        Assert.Equal(["☒ First", "☒ First", ""], limited.Document.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.Single(limited.Diagnostics, diagnostic => diagnostic.Code == "docx.control.limit");

        DocumentReadResult ReadWithin(long maxBytes)
        {
            using var stream = new MemoryStream(package, writable: false);
            return new DocxDocumentCodec().Read(stream, new DocumentReadOptions(new DocumentLimits(maxDocumentBytes: maxBytes)));
        }

        static string Relationships(string content) => "<Relationships xmlns='" + packageNamespace + "'>" + content + "</Relationships>";
        static string Relationship(string id, string type, string target) =>
            "<Relationship Id='" + id + "' Type='" + type + "' Target='" + target + "'/>";
    }

    [Fact]
    public void A_Control_Of_Another_Class_Is_Not_Read()
    {
        Assert.Null(DocxActiveX.Read("{8BD21D10-EC42-11CE-9E0D-00AA006002F3}", CompoundFile(MorphData("1", "Yes"))));
    }

    [Fact]
    public void The_Compound_Chain_Walk_Requires_Its_Designated_Terminator()
    {
        Assert.Equal([0, 2, 1], DocxActiveX.ReadSectorChain(0, [2, -2, 1], 3));
        Assert.Empty(Assert.IsType<List<int>>(DocxActiveX.ReadSectorChain(-2, [], 0)));
        Assert.Null(DocxActiveX.ReadSectorChain(0, [2, -2, 1], 2));
        Assert.Null(DocxActiveX.ReadSectorChain(0, [1, -1], 2));
        Assert.Null(DocxActiveX.ReadSectorChain(0, [1, 0], 2));
    }

    [Fact]
    public void Compound_Stream_Lookup_Also_Finds_Contents_Under_A_Storage()
    {
        byte[] contents = MorphData("1", "Nested");
        byte[] file = CompoundFile(contents, nested: true);
        Assert.Equal(contents, DocxActiveX.ReadCompoundStream(file, "contents"));
    }

    /// <summary>A MorphDataControl stating DisplayStyle (check box), Value and Caption.</summary>
    private static byte[] MorphData(string value, string caption)
    {
        byte[] valueBytes = Encoding.Unicode.GetBytes(value), captionBytes = Encoding.Unicode.GetBytes(caption);
        var data = new List<byte> { 0, 2, 0, 0 };
        data.AddRange(BitConverter.GetBytes(0x00C00040UL));          // DisplayStyle, Value, Caption
        data.AddRange([4, 0, 0, 0]);                                   // DisplayStyle = check box, padded
        data.AddRange(BitConverter.GetBytes(valueBytes.Length));
        data.AddRange(BitConverter.GetBytes(captionBytes.Length));
        foreach (byte[] text in new[] { valueBytes, captionBytes })
        {
            data.AddRange(text);
            while (data.Count % 4 != 0)
                data.Add(0);
        }
        byte[] bytes = [.. data];
        BitConverter.GetBytes((ushort)(bytes.Length - 4)).CopyTo(bytes, 2);
        return bytes;
    }

    /// <summary>
    /// A version 3 compound file of 512-byte sectors holding one small stream,
    /// <c>contents</c>, in the mini stream: FAT, directory, mini FAT and mini
    /// stream in sectors 0 to 3. The nested case adds a parent storage.
    /// </summary>
    private static byte[] CompoundFile(byte[] contents, bool nested = false)
    {
        byte[] file = new byte[512 * 5];
        void Int(int at, int value) => BitConverter.GetBytes(value).CopyTo(file, at);
        void Short(int at, short value) => BitConverter.GetBytes(value).CopyTo(file, at);
        BitConverter.GetBytes(0xE11AB1A1E011CFD0UL).CopyTo(file, 0);
        Short(0x18, 0x3E); Short(0x1A, 3); Short(0x1C, unchecked((short)0xFFFE)); Short(0x1E, 9); Short(0x20, 6);
        Int(0x2C, 1); Int(0x30, 1); Int(0x38, 4096); Int(0x3C, 2); Int(0x40, 1); Int(0x44, -2);
        for (int i = 0; i < 109; i++)
            Int(0x4C + i * 4, i == 0 ? 0 : -1);

        int Sector(int index) => (index + 1) * 512;
        for (int i = 0; i < 128; i++)
            Int(Sector(0) + i * 4, i == 0 ? -3 : i < 4 ? -2 : -1);

        void Entry(int index, string name, byte type, int start, int size, int child = -1)
        {
            int at = Sector(1) + index * 128;
            byte[] encoded = Encoding.Unicode.GetBytes(name + "\0");
            encoded.CopyTo(file, at);
            Short(at + 0x40, (short)encoded.Length);
            file[at + 0x42] = type;
            Int(at + 0x44, -1); Int(at + 0x48, -1); Int(at + 0x4C, child);
            Int(at + 0x74, start); Int(at + 0x78, size);
        }
        int miniSectors = (contents.Length + 63) / 64;
        Entry(0, "Root Entry", 5, 3, miniSectors * 64, child: 1);
        if (nested)
            Entry(1, "Control", 1, -2, 0, child: 2);
        Entry(nested ? 2 : 1, "contents", 2, 0, contents.Length);

        for (int i = 0; i < 128; i++)
            Int(Sector(2) + i * 4, i < miniSectors - 1 ? i + 1 : i == miniSectors - 1 ? -2 : -1);
        contents.CopyTo(file, Sector(3));
        return file;
    }
}
