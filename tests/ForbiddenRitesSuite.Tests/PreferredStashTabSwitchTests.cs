using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class PreferredStashTabSwitchTests
    {
        [Theory]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, false)]
        [InlineData(5, false)]
        public void ShouldAttemptPreferredStashTabSwitch_CapsAtMaxFailures(int failures, bool expected)
        {
            Assert.Equal(expected, TownVendorAndStashTask.ShouldAttemptPreferredStashTabSwitch(failures));
        }

        [Fact]
        public void MaxPreferredTabSwitchFailures_IsTwo()
        {
            Assert.Equal(2, TownVendorAndStashTask.MaxPreferredTabSwitchFailures);
        }
    }
}
