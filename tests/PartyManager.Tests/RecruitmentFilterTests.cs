using PartyManager.Filters;
using Xunit;

namespace PartyManager.Tests
{
    public class RecruitmentFilterTests
    {
        [Fact]
        public void IsAnyRoleEnabled_AllowsShieldInfantryWithThrowingWhenSkirmishersDisabled()
        {
            var settings = DefaultSettings();
            settings.RecruitShieldInfantry = true;
            settings.RecruitSkirmishers = false;

            // Cast enum values to check IsAnyRoleEnabled using int cast or helper
            bool allowed = RecruitmentFilter.IsAnyRoleEnabled(
                (RecruitmentFilter.RecruitmentRole)((int)RecruitmentFilter.RecruitmentRole.ShieldInfantry | (int)RecruitmentFilter.RecruitmentRole.Skirmisher),
                settings);

            Assert.True(allowed);
        }

        [Fact]
        public void IsAnyRoleEnabled_RejectsSkirmisherOnlyWhenSkirmishersDisabled()
        {
            var settings = DefaultSettings();
            settings.RecruitShieldInfantry = true;
            settings.RecruitSkirmishers = false;

            bool allowed = RecruitmentFilter.IsAnyRoleEnabled(
                RecruitmentFilter.RecruitmentRole.Skirmisher,
                settings);

            Assert.False(allowed);
        }

        [Theory]
        [InlineData(TroopClassifier.TroopRole.LightInfantry, 1 << 0)]
        [InlineData(TroopClassifier.TroopRole.ShieldInfantry, 1 << 1)]
        [InlineData(TroopClassifier.TroopRole.ShockInfantry, 1 << 2)]
        [InlineData(TroopClassifier.TroopRole.Skirmisher, 1 << 3)]
        [InlineData(TroopClassifier.TroopRole.FootArcher, 1 << 4)]
        [InlineData(TroopClassifier.TroopRole.Crossbowman, 1 << 5)]
        [InlineData(TroopClassifier.TroopRole.MeleeCavalry, 1 << 6)]
        [InlineData(TroopClassifier.TroopRole.HorseArcher, 1 << 7)]
        [InlineData(TroopClassifier.TroopRole.PikeInfantry, 1 << 8)]
        [InlineData(TroopClassifier.TroopRole.SpearInfantry, 1 << 9)]
        [InlineData(TroopClassifier.TroopRole.MountedSkirmisher, 1 << 10)]
        [InlineData(TroopClassifier.TroopRole.Lancer, 1 << 11)]
        [InlineData(TroopClassifier.TroopRole.Slinger, 1 << 12)]
        [InlineData(TroopClassifier.TroopRole.MountedCrossbowman, 1 << 13)]
        [InlineData(TroopClassifier.TroopRole.MountedSlinger, 1 << 14)]
        public void MapTroopRole_MapsToCorrectRecruitmentRole(TroopClassifier.TroopRole input, int expected)
        {
            var mapped = RecruitmentFilter.MapTroopRole(input);
            Assert.Equal(expected, (int)mapped);
        }

        [Fact]
        public void IsAnyRoleEnabled_AllowsPikeInfantryWhenShieldInfantryDisabled()
        {
            var settings = DefaultSettings();
            settings.RecruitShieldInfantry = false;
            settings.RecruitPikeInfantry = true;

            bool allowed = RecruitmentFilter.IsAnyRoleEnabled(
                RecruitmentFilter.RecruitmentRole.PikeInfantry,
                settings);

            Assert.True(allowed);
        }

        [Theory]
        [InlineData(TroopClassifier.TroopRole.Lancer)]
        [InlineData(TroopClassifier.TroopRole.Slinger)]
        [InlineData(TroopClassifier.TroopRole.MountedCrossbowman)]
        [InlineData(TroopClassifier.TroopRole.MountedSlinger)]
        public void NewRoleFilters_RespectTheirSettings(TroopClassifier.TroopRole troopRole)
        {
            var settings = DefaultSettings();
            var role = RecruitmentFilter.MapTroopRole(troopRole);
            Assert.False(RecruitmentFilter.IsAnyRoleEnabled(role, settings));
            switch (troopRole)
            {
                case TroopClassifier.TroopRole.Lancer: settings.RecruitLancers = true; break;
                case TroopClassifier.TroopRole.Slinger: settings.RecruitSlingers = true; break;
                case TroopClassifier.TroopRole.MountedCrossbowman: settings.RecruitMountedCrossbowmen = true; break;
                case TroopClassifier.TroopRole.MountedSlinger: settings.RecruitMountedSlingers = true; break;
            }
            Assert.True(RecruitmentFilter.IsAnyRoleEnabled(role, settings));
        }

        private static Settings DefaultSettings()
        {
            return new Settings
            {
                RecruitLightInfantry = false,
                RecruitShieldInfantry = false,
                RecruitSpearInfantry = false,
                RecruitShockInfantry = false,
                RecruitPikeInfantry = false,
                RecruitSkirmishers = false,
                RecruitFootArchers = false,
                RecruitCrossbowmen = false,
                RecruitMeleeCavalry = false,
                RecruitMountedSkirmisher = false,
                RecruitLancers = false,
                RecruitSlingers = false,
                RecruitMountedCrossbowmen = false,
                RecruitMountedSlingers = false,
                RecruitHorseArchers = false
            };
        }
    }
}
