namespace Reader.Core.Tests;

public class TextCleanerTests
{
    private readonly TextCleaner _cleaner = new();

    private IReadOnlyList<string> Clean(params string[][] pages) => _cleaner.Clean(pages);

    [Fact]
    public void Empty_input_gives_no_paragraphs()
    {
        Assert.Empty(Clean());
        Assert.Empty(Clean([]));
        Assert.Empty(Clean(["", "   "]));
    }

    [Fact]
    public void Wrapped_lines_are_joined_and_blank_lines_split_paragraphs()
    {
        var result = Clean(["The quick brown fox", "jumps over the dog.", "", "A second", "paragraph."]);

        Assert.Equal(["The quick brown fox jumps over the dog.", "A second paragraph."], result);
    }

    [Fact]
    public void Hyphenated_line_break_is_joined()
    {
        Assert.Equal(["Detta är ett exempel på text."], Clean(["Detta är ett exem-", "pel på text."]));
        Assert.Equal(["An important consideration."], Clean(["An impor-", "tant consideration."]));
    }

    [Fact]
    public void Soft_hyphen_at_line_end_is_joined()
    {
        Assert.Equal(["Ett långt ord."], Clean(["Ett lång­", "t ord."]));
    }

    [Theory]
    [InlineData("Skicka ett e-", "post i dag.", "Skicka ett e-post i dag.")]
    [InlineData("Vi bor i Nord-", "Amerika nu.", "Vi bor i Nord-Amerika nu.")]
    [InlineData("En ny CD-", "skiva kom.", "En ny CD-skiva kom.")]
    [InlineData("A 3-", "page report.", "A 3-page report.")]
    public void Real_hyphens_are_kept(string first, string second, string expected)
    {
        Assert.Equal([expected], Clean([first, second]));
    }

    [Fact]
    public void Lowercase_compound_split_at_its_hyphen_is_joined_without_it_known_limitation()
    {
        // "well-known" cannot be told from "impor-tant" without a dictionary; best effort joins it.
        Assert.Equal(["It was a wellknown fact."], Clean(["It was a well-", "known fact."]));
    }

    [Fact]
    public void Repeated_header_and_footer_are_dropped_over_three_pages()
    {
        var result = Clean(
            ["Annual Report 2026", "First page body text.", "Page 1 of 3"],
            ["Annual Report 2026", "Second page body text.", "Page 2 of 3"],
            ["Annual Report 2026", "Third page body text.", "Page 3 of 3"]);

        Assert.Equal(["First page body text.", "Second page body text.", "Third page body text."], result);
    }

    [Fact]
    public void Header_with_changing_number_is_dropped()
    {
        var result = Clean(
            ["Kapitel 1 – Rapport", "Text ett.", "", "1"],
            ["Kapitel 1 – Rapport", "Text två.", "", "2"],
            ["Kapitel 1 – Rapport", "Text tre.", "", "3"],
            ["Kapitel 1 – Rapport", "Text fyra.", "", "4"]);

        Assert.Equal(["Text ett.", "Text två.", "Text tre.", "Text fyra."], result);
    }

    [Theory]
    [InlineData("- 3 -")]
    [InlineData("– 12 –")]
    [InlineData("Page 3")]
    [InlineData("page 3 of 10")]
    [InlineData("Sida 3")]
    [InlineData("Sida 3 av 10")]
    [InlineData("3 / 10")]
    public void Labelled_page_numbers_are_dropped(string pageNumber)
    {
        var result = Clean(["Body text here.", pageNumber], [pageNumber, "More body text."]);

        Assert.Equal(["Body text here.", "More body text."], result);
    }

    [Fact]
    public void One_page_keeps_a_bare_number_but_drops_the_labelled_page_number()
    {
        Assert.Equal(["Body text. 2026"], Clean(["Sida 1 av 1", "Body text.", "2026"]));
    }

    [Fact]
    public void Bare_numbers_equal_to_the_page_position_are_dropped()
    {
        var result = Clean(["First page text.", "1"], ["Second page text.", "2"]);

        Assert.Equal(["First page text.", "Second page text."], result);
    }

    [Fact]
    public void Excerpt_page_numbers_are_dropped_as_a_sequence()
    {
        var result = Clean(
            ["Chapter text one.", "37"],
            ["Chapter text two.", "38"],
            ["Chapter text three.", "39"]);

        Assert.Equal(["Chapter text one.", "Chapter text two.", "Chapter text three."], result);
    }

    [Fact]
    public void One_page_keeps_a_bare_number_equal_to_its_position()
    {
        Assert.Equal(["1 Body text."], Clean(["1", "Body text."]));
    }

    [Fact]
    public void Unrelated_bare_numbers_at_page_ends_are_kept_on_three_pages()
    {
        var result = Clean(
            ["The first year was", "1999"],
            ["The next one was", "2010"],
            ["The last one is", "2026"]);

        // The numbers do not end sentences, so the page breaks do not end the paragraph.
        Assert.Equal(["The first year was 1999 The next one was 2010 The last one is 2026"], result);
    }

    [Fact]
    public void A_single_page_number_shaped_line_on_two_pages_is_kept()
    {
        var result = Clean(["First page text."], ["Second page text.", "2"]);

        Assert.Equal(["First page text.", "Second page text. 2"], result);
    }

    [Fact]
    public void Single_page_keeps_all_body_text()
    {
        var lines = new[] { "Rubrik", "Första raden i texten.", "Andra raden i texten.", "Sista raden." };

        var result = Clean(lines);

        Assert.Equal(["Rubrik Första raden i texten. Andra raden i texten. Sista raden."], result);
    }

    [Fact]
    public void Paragraph_continues_across_page_break_when_sentence_is_unfinished()
    {
        var result = Clean(["The sentence starts here and"], ["ends on the next page."]);

        Assert.Equal(["The sentence starts here and ends on the next page."], result);
    }

    [Fact]
    public void Page_break_after_finished_sentence_starts_new_paragraph()
    {
        var result = Clean(["The first page ends here."], ["The second page starts."]);

        Assert.Equal(["The first page ends here.", "The second page starts."], result);
    }

    [Fact]
    public void Whitespace_is_normalized()
    {
        Assert.Equal(["Två ord"], Clean(["  Två \t  ord  "]));
    }
}
