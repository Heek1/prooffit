using ProofFit.Api.Features.Analyses.Matching;

namespace ProofFit.Api.Tests.Matching;

public class QuoteFinderTests
{
    [Theory]
    [InlineData("Built APIs with ASP.NET Core", "built apis", "Built APIs")]
    [InlineData("Built   APIs with\tASP.NET Core", "APIs with ASP.NET", "APIs with\tASP.NET")]
    [InlineData("Led the team’s move to Kubernetes", "team's move", "team’s move")]
    [InlineData("Backend developer, 2019 – 2023", "2019 - 2023", "2019 – 2023")]
    [InlineData("C# and .NET", "C#", "C#")]
    [InlineData("Wrote services in Go", "\"Go\".", "Go")]
    public void Finds_the_words_as_a_reader_would_and_returns_the_lines_own_spelling(string line, string piece, string expected)
    {
        Assert.Equal(expected, QuoteFinder.Find(line, piece));
    }

    [Theory]
    [InlineData("Frontend in JavaScript and TypeScript", "Java")]
    [InlineData("Worked with Golang", "Go")]
    [InlineData("Built APIs with ASP.NET Core", "Kubernetes")]
    [InlineData("Built APIs", "")]
    public void Finds_nothing_that_is_not_a_whole_word_of_the_line(string line, string piece)
    {
        Assert.Null(QuoteFinder.Find(line, piece));
    }

    [Fact]
    public void Splits_a_quote_at_each_ellipsis_and_leaves_out_punctuation()
    {
        Assert.Equal(["Built APIs", "PostgreSQL"], QuoteFinder.Pieces("\"Built APIs ... PostgreSQL.\""));
        Assert.Equal(["Docker", "Redis"], QuoteFinder.Pieces("Docker … Redis"));
        Assert.Empty(QuoteFinder.Pieces(" … , "));
    }
}
