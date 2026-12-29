using SwiboStyle.Ssg.Lint;
using SwiboStyle.Ssg.TextImages;

namespace SwiboStyle.Ssg.Tests;

public sealed class CharacterRulesTests
{
    private static string[] Check(ISourceRule rule, string text)
        => [.. new SourceLinter().Add(rule).CheckText("chapter.md", text).Select(diagnostic => diagnostic.ToString())];

    [Fact]
    public void ReportsARadicalWithTheIdeographItStandsFor()
    {
        var found = Check(new RadicalCharacters(), "# 題\n\n意\u2F92を聞く。\u2E80 と書いた。\n");

        Assert.Equal(
            [
                "chapter.md(3,2): warning SSGC001: '\u2F92' (U+2F92) is a radical, not the ideograph '見' (U+898B). Write the ideograph.",
                "chapter.md(3,7): warning SSGC001: '\u2E80' (U+2E80) is a radical, not an ideograph. Write the ideograph it stands for.",
            ],
            found);
    }

    [Fact]
    public void ReportsWhatPastingLeavesBehind()
    {
        var found = Check(new PastedCharacters(), "A \uFB01ne co\u00ADpy \uFFFD and \uE000.\n");

        Assert.Equal(
            [
                "chapter.md(1,3): warning SSGC002: '\uFB01' (U+FB01) is a ligature in one character. Write 'fi'.",
                "chapter.md(1,9): warning SSGC002: U+00AD is a soft hyphen, which cannot be seen. Take it out.",
                "chapter.md(1,13): warning SSGC002: U+FFFD is the replacement character: a character was lost before the text got here.",
                "chapter.md(1,19): warning SSGC002: U+E000 is a private use character. It shows as something else, or as nothing, in another font.",
            ],
            found);
    }

    [Fact]
    public void ReportsCharactersThatCannotBeSeenAndLetsTheUsualSpacesThrough()
    {
        var found = Check(new InvisibleCharacters(), "a b\u00A0c\u3000d\te\u200Df\n\u200Bg\u2003h\u202Ei\u0007\n");

        Assert.Equal(
            [
                "chapter.md(2,1): warning SSGC003: U+200B is a format character, which cannot be seen. Reading systems do not agree on it; take it out or write what was meant.",
                "chapter.md(2,3): warning SSGC003: U+2003 is a space other than the plain, no-break and ideographic spaces. Reading systems do not agree on it; take it out or write what was meant.",
                "chapter.md(2,5): warning SSGC003: U+202E is a format character, which cannot be seen. Reading systems do not agree on it; take it out or write what was meant.",
                "chapter.md(2,7): warning SSGC003: U+0007 is a control character. Reading systems do not agree on it; take it out or write what was meant.",
            ],
            found);
        Assert.Empty(Check(new InvisibleCharacters(0x200B), "a\u200Bb\n"));
    }

    [Fact]
    public void ReportsOneCharacterWrittenBothWaysInAFile()
    {
        var found = Check(new CharacterForms(), "十時\u301C十二時\n\n1\uFF5E2、3\u301C4、\u2015\u2015と\u2014\u2014\n");

        Assert.Equal(
            [
                "chapter.md(3,2): warning SSGC004: The wave dash is written as '\uFF5E' (U+FF5E) here and as '\u301C' (U+301C) on line 1. Keep to one.",
                "chapter.md(3,6): warning SSGC004: The wave dash is written as '\u301C' (U+301C) here and as '\uFF5E' (U+FF5E) on line 3. Keep to one.",
                "chapter.md(3,12): warning SSGC004: The dash is written as '\u2014' (U+2014) here and as '\u2015' (U+2015) on line 3. Keep to one.",
                "chapter.md(3,13): warning SSGC004: The dash is written as '\u2014' (U+2014) here and as '\u2015' (U+2015) on line 3. Keep to one.",
            ],
            found);
        Assert.Empty(Check(new CharacterForms(), "1\uFF5E2、3\uFF5E4\n"));
    }

    [Fact]
    public void ReportsEveryCharacterOfTheOtherFamilyWhenOneIsPreferred()
    {
        var found = Check(new CharacterForms(CharacterFamily.Jis), "1\uFF5E2、3\u301C4、5\uFF0D6、\u2015\u2015\n");

        Assert.Equal(
            [
                "chapter.md(1,2): warning SSGC004: The wave dash is written as '\uFF5E' (U+FF5E). The sources keep to '\u301C' (U+301C).",
                "chapter.md(1,10): warning SSGC004: The minus sign is written as '\uFF0D' (U+FF0D). The sources keep to '\u2212' (U+2212).",
            ],
            found);
    }

    [Fact]
    public void ReportsTextThatIsNotComposed()
    {
        var found = Check(new UnnormalizedText(), "か\u3099っこう\n\u8C48と\uF900\n");

        Assert.Equal(
            [
                "chapter.md(1,1): warning SSGC005: 'か\u3099' is written as U+304B U+3099. Write it composed, as U+304C.",
                "chapter.md(2,3): warning SSGC005: '\uF900' (U+F900) is a compatibility character that normalization replaces with '\u8C48' (U+8C48). Write the one that is meant, or turn the rule off for it.",
            ],
            found);
        Assert.Empty(Check(new UnnormalizedText(), "がっこう、あ\u309B\n"));
    }

    [Fact]
    public void ReportsEachCharacterOutsideASetOnceWithItsCount()
    {
        var found = Check(new AllowedCharacters(CharacterSet.BasicMultilingualPlane, "the Basic Multilingual Plane"), "\U00020BB7野家\n\n\U00020BB7と😀\n");

        Assert.Equal(
            [
                "chapter.md(1,1): warning SSGC006: '\U00020BB7' (U+20BB7) is not in the Basic Multilingual Plane. The file writes it 2 times.",
                "chapter.md(3,4): warning SSGC006: '😀' (U+1F600) is not in the Basic Multilingual Plane.",
            ],
            found);
    }

    [Fact]
    public void KeepsOneRuleForEachSetByItsIdentifier()
    {
        var linter = new SourceLinter()
            .Add(new AllowedCharacters(CharacterSet.Of("あい"), "the first list", "BOOK001"))
            .Add(new AllowedCharacters(CharacterSet.Of("あう"), "the second list", "BOOK002"), DiagnosticSeverity.Error);

        Assert.Equal(
            [
                "chapter.md(1,2): error BOOK002: 'い' (U+3044) is not in the second list.",
                "chapter.md(1,3): warning BOOK001: 'う' (U+3046) is not in the first list.",
            ],
            linter.CheckText("chapter.md", "あいう\n").Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void ReadsACharacterSetFromLinesOfCodePointsAndRanges()
    {
        var set = CharacterSet.Parse("\uFEFF# what the reader shows\n3042\nU+3044 # i\n0x3046\n\n4e00-4e02\n20000..20001\n2f9f4\r\n");

        Assert.Equal(9, set.Count);
        Assert.True(set.Contains(0x3042));
        Assert.False(set.Contains(0x3043));
        Assert.True(set.Contains(0x4E01));
        Assert.False(set.Contains(0x4E03));
        Assert.True(set.Contains(0x20001));
        Assert.True(set.Contains(0x2F9F4));
        Assert.Equal(10, set.Union(CharacterSet.Of("あ𠮷")).Count);
    }

    [Theory]
    [InlineData("3042\nzz\n", "the character list(2): 'zz' is not a code point or a range of code points in hexadecimal.")]
    [InlineData("3046-3042\n", "the character list(1): '3046-3042' is not a code point or a range of code points in hexadecimal.")]
    [InlineData("110000\n", "the character list(1): '110000' is not a code point or a range of code points in hexadecimal.")]
    public void RefusesALineThatIsNotACodePoint(string text, string message)
        => Assert.Equal(message, Assert.Throws<FormatException>(() => CharacterSet.Parse(text)).Message);

    [Fact]
    public void ReadsTheCharactersAFontHolds()
    {
        var set = SkiaCharacterSets.FromFont(Path.Combine(AppContext.BaseDirectory, "Fonts", "TextSubset.ttf"));

        Assert.InRange(set.Count, 1, 10_000);
        Assert.False(set.Contains(0x1F600));
        Assert.Throws<InvalidDataException>(() => SkiaCharacterSets.FromFont(typeof(CharacterRulesTests).Assembly.Location));
    }

    [Fact]
    public void TurnsACharacterRuleOffWhereTheSourceSaysSo()
    {
        var found = Check(new RadicalCharacters(), "<!-- lint-disable-next-line SSGC001 -->\n部首の\u2F92を説明する。\n\n\u2F92\n");

        Assert.Equal(["chapter.md(4,1): warning SSGC001: '\u2F92' (U+2F92) is a radical, not the ideograph '見' (U+898B). Write the ideograph."], found);
    }

    [Fact]
    public void AnAllowedLineDoesNotHideTheSameCharacterElsewhere()
    {
        var found = Check(new AllowedCharacters(CharacterSet.BasicMultilingualPlane, "the Basic Multilingual Plane"), "<!-- lint-disable-next-line SSGC006 -->\n\U0001F600\n\n\U0001F600\n");

        Assert.Equal(["chapter.md(4,1): warning SSGC006: '\U0001F600' (U+1F600) is not in the Basic Multilingual Plane."], found);
    }

    [Fact]
    public void AnAllowedLineIsNotPartOfAMixture()
    {
        var found = Check(new CharacterForms(), "<!-- lint-disable-next-line SSGC004 -->\n\u301C\n\n\uFF5E\n");

        Assert.Empty(found);
    }
}
