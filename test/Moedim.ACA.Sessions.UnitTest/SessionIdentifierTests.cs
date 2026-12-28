namespace Moedim.ACA.Sessions.UnitTest;

public class SessionIdentifierTests
{
    [Theory]
    [InlineData("abcd", true)]
    [InlineData("A-b_9012", true)]
    [InlineData("abc", false)]
    [InlineData("abcd\n", false)]
    [InlineData("ab cd", false)]
    [InlineData("abcd&x=1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_ChecksPattern(string? id, bool expected)
        => Assert.Equal(expected, SessionIdentifier.IsValid(id));

    [Fact]
    public void IsValid_EnforcesMaximumLength()
    {
        Assert.True(SessionIdentifier.IsValid(new string('a', 128)));
        Assert.False(SessionIdentifier.IsValid(new string('a', 129)));
    }

    [Fact]
    public void Validate_WithInvalidId_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentException>(() => SessionIdentifier.Validate("a", "myParam"));

        Assert.Equal("myParam", ex.ParamName);
    }

    [Fact]
    public void NewId_Returns32LowercaseHexAndIsUnique()
    {
        var first = SessionIdentifier.NewId();

        Assert.Matches("^[0-9a-f]{32}$", first);
        Assert.NotEqual(first, SessionIdentifier.NewId());
    }
}
