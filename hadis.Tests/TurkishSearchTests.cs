using hadis.Helpers;

namespace hadis.Tests
{
    public class TurkishSearchTests
    {
        [Theory]
        [InlineData("fatiha", "Fâtiha")]
        [InlineData("FATİHA", "Fâtiha")]
        [InlineData("ihlas", "İhlâs")]
        [InlineData("ıhlas", "İhlâs")]
        [InlineData("muminun", "Mü'minûn")]
        [InlineData("müminun", "Mü’minûn")]
        [InlineData("sura", "Şûrâ")]
        [InlineData("zumer", "Zümer")]
        [InlineData("mekki", "Mekkî")]
        [InlineData("COCUK", "çocuk")]
        public void MatchesIgnoringAccentsAndCase(string query, string text)
        {
            Assert.True(TurkishSearch.Contains(text, TurkishSearch.Normalize(query)));
        }

        [Fact]
        public void DoesNotMatchUnrelatedText()
        {
            Assert.False(TurkishSearch.Contains("Bakara", TurkishSearch.Normalize("fatiha")));
        }

        [Fact]
        public void EmptyQueryMatchesEverything()
        {
            Assert.True(TurkishSearch.Contains("Fâtiha", TurkishSearch.Normalize("  ".Trim())));
            Assert.Equal(string.Empty, TurkishSearch.Normalize(null));
        }
    }
}
