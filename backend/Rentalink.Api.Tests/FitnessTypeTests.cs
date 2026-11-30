using Rentalink.Api.Services.Recognition;

namespace Rentalink.Api.Tests;

public class FitnessTypeTests
{
    [Theory]
    [InlineData("COF", "COF")]
    [InlineData("Certificate of Fitness", "COF")]
    [InlineData("wof", "WOF")]
    [InlineData("Warrant of Fitness", "WOF")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Label_type_is_normalised(string? read, string? expected) => Assert.Equal(expected, DocumentKinds.FitnessType(read));
}
