using System.Text;
using Reader.Core;

namespace Reader.Core.Tests;

public class MarkdownTextReaderTests
{
    private static IReadOnlyList<string> Read(params string[] lines) => MarkdownTextReader.Paragraphs(string.Join("\n", lines));

    [Fact]
    public void Headings_are_paragraphs_of_their_own_without_the_markers()
        => Assert.Equal(
            ["Title", "Intro text on two lines.", "Section", "Body.", "Setext title", "More.", "Second level", "End."],
            Read("# Title", "Intro text", "on two lines.", "## Section ##", "Body.", "", "Setext title", "====", "More.", "", "Second level", "---", "End."));

    [Fact]
    public void Emphasis_code_and_strikethrough_keep_only_their_text()
        => Assert.Equal(
            ["Some bold, strong, italic, slanted and bold italic text, with code and gone."],
            Read("Some **bold**, __strong__, *italic*, _slanted_ and ***bold italic*** text, with `code` and ~~gone~~."));

    [Fact]
    public void Emphasis_may_span_a_line_break()
        => Assert.Equal(["A very long remark here."], Read("A **very long", "remark** here."));

    [Fact]
    public void Underscores_and_asterisks_that_are_not_emphasis_stay()
        => Assert.Equal(
            ["Call snake_case_name and compute 2 * 3 * 4.", "Keep *this* and `that` as written: a_b in __init__.py."],
            Read("Call snake_case_name and compute 2 * 3 * 4.", "", @"Keep \*this\* and \`that\` as written: `a_b` in `__init__.py`."));

    [Fact]
    public void Links_and_images_keep_their_text_and_definitions_are_dropped()
        => Assert.Equal(
            ["See the docs, the guide and https://example.com/a_b for more.", "A diagram of the flow"],
            Read(
                "See [the docs](https://example.com/docs \"Docs\"), [the guide][guide] and <https://example.com/a_b> for more.",
                "",
                "![A diagram of the flow](images/flow.png)",
                "",
                "![](images/decoration.png)",
                "",
                "[guide]: https://example.com/guide"));

    [Fact]
    public void List_items_are_paragraphs_and_numbers_are_kept()
        => Assert.Equal(
            ["Shopping:", "Milk and more milk", "Bread", "Done task", "Open task", "1. First step", "2) Second step"],
            Read("Shopping:", "- Milk", "  and more milk", "* Bread", "- [x] Done task", "+ [ ] Open task", "1. First step", "2) Second step"));

    [Fact]
    public void Code_blocks_front_matter_and_comments_are_skipped()
        => Assert.Equal(
            ["Before.", "After the code.", "The end."],
            Read(
                "---", "title: Hidden", "tags: [a, b]", "---",
                "Before.",
                "```csharp", "var x = 1; // # not a heading", "```",
                "After the code.",
                "<!-- a note", "", "over several lines -->",
                "~~~", "plain fence", "~~~",
                "The end."));

    [Fact]
    public void Block_quotes_rules_and_html_lose_their_markup()
        => Assert.Equal(
            ["A quoted line that continues.", "Be careful.", "Above the rule.", "Below the rule.", "Centered text & more", "Line one line two"],
            Read(
                "> A quoted line", "> that continues.", "",
                "> [!WARNING]", "> Be careful.", "",
                "Above the rule.", "", "***", "", "Below the rule.", "",
                "<div align=\"center\">Centered <b>text</b> &amp; more</div>", "",
                "Line one<br>line two"));

    [Fact]
    public void Table_rows_are_paragraphs_with_the_cells_separated_by_commas()
        => Assert.Equal(
            ["Name, Age", "Åsa, 42", "Örjan, 7"],
            Read("| Name | Age |", "|:-----|----:|", "| **Åsa** | 42 |", "| Örjan | 7 |"));

    [Fact]
    public void Footnotes_keep_their_text_without_the_markers()
        => Assert.Equal(
            ["A claim.", "The source of the claim."],
            Read("A claim.[^1]", "", "[^1]: The source of the claim."));

    [Fact]
    public void Read_decodes_like_a_text_file_and_handles_windows_line_endings()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("# Rubrik\r\n\r\nÅsa läser *högt*.\r\n")).ToArray();
        Assert.Equal(["Rubrik", "Åsa läser högt."], MarkdownTextReader.Read(bytes));
        Assert.Empty(MarkdownTextReader.Read(Encoding.UTF8.GetBytes("\n  \n")));
    }
}
