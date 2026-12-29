using OCPP.Core.Management.Statistics;

namespace OCPP.Core.Management.Tests
{
    public class StatisticsCalculatorTests
    {
        private static readonly DateTime Now = new DateTime(2026, 6, 15, 12, 0, 0);

        [Fact]
        public void Year_SumsPerMonthAndConnector()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2026, 1, 10, 18, 0, 0), 10),
                Tx("CP1|1", new DateTime(2026, 1, 20, 18, 0, 0), 5),
                Tx("CP1|2", new DateTime(2026, 3, 5, 18, 0, 0), 7.5),
            };

            StatisticsResult result = StatisticsCalculator.Calculate(transactions, Filter(2026));

            Assert.Equal(12, result.Rows.Count);
            Assert.Equal(new[] { "CP1|1", "CP1|2" }, result.Series.Select(s => s.Key));
            Assert.Equal(15, result.Rows[0].Value("CP1|1")!.Energy);
            Assert.Equal(2, result.Rows[0].Value("CP1|1")!.Sessions);
            Assert.Null(result.Rows[0].Value("CP1|2"));
            Assert.Equal(7.5, result.Rows[2].Total.Energy);
            Assert.Equal(22.5, result.Total.Energy);
            Assert.Equal(3, result.Total.Sessions);
        }

        [Fact]
        public void Transaction_CountsInMonthOfStart()
        {
            // starts on New Year's Eve, ends in January
            StatisticsTransaction tx = Tx("CP1|1", new DateTime(2025, 12, 31, 22, 0, 0), 20, hours: 4);

            StatisticsResult result2025 = StatisticsCalculator.Calculate(new[] { tx }, Filter(2025));
            StatisticsResult result2026 = StatisticsCalculator.Calculate(new[] { tx }, Filter(2026));

            Assert.Equal(20, result2025.Rows[11].Total.Energy);
            Assert.Equal(0, result2026.Total.Sessions);
        }

        [Fact]
        public void Filters_RestrictTransactions_EmptyGroupMatchesNoGroup()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2026, 2, 1), 10, tag: "A", group: "FAMILY"),
                Tx("CP1|2", new DateTime(2026, 2, 2), 20, tag: "B", group: ""),
                Tx("CP2|1", new DateTime(2026, 2, 3), 40, tag: "C", group: ""),
            };

            StatisticsFilter byConnector = Filter(2026);
            byConnector.Connectors = new HashSet<string>() { "CP1|1", "CP1|2" };
            StatisticsFilter byTag = Filter(2026);
            byTag.Tags = new HashSet<string>() { "C" };
            StatisticsFilter noGroup = Filter(2026);
            noGroup.Groups = new HashSet<string>() { "" };

            Assert.Equal(30, StatisticsCalculator.Calculate(transactions, byConnector).Total.Energy);
            Assert.Equal(40, StatisticsCalculator.Calculate(transactions, byTag).Total.Energy);
            Assert.Equal(60, StatisticsCalculator.Calculate(transactions, noGroup).Total.Energy);
        }

        [Fact]
        public void Split_ByTagAndGroup()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2026, 2, 1), 10, tag: "A", group: "G1"),
                Tx("CP1|2", new DateTime(2026, 2, 2), 20, tag: "B", group: "G1"),
                Tx("CP1|2", new DateTime(2026, 2, 3), 5, tag: "A", group: "G1"),
            };

            StatisticsFilter byTag = Filter(2026);
            byTag.Split = StatisticsSplit.Tag;
            StatisticsFilter byGroup = Filter(2026);
            byGroup.Split = StatisticsSplit.Group;

            StatisticsResult tags = StatisticsCalculator.Calculate(transactions, byTag);
            StatisticsResult groups = StatisticsCalculator.Calculate(transactions, byGroup);

            Assert.Equal(new[] { "Tag A", "Tag B" }, tags.Series.Select(s => s.Name));
            Assert.Equal(15, tags.Rows[1].Value("A")!.Energy);
            Assert.Single(groups.Series);
            Assert.Equal(35, groups.Rows[1].Value("G1")!.Energy);
        }

        [Fact]
        public void PreviousYear_FullValuesForChart_ComparisonOnlyUpToToday()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2025, 3, 1), 10),
                Tx("CP1|1", new DateTime(2025, 6, 10), 4),
                Tx("CP1|1", new DateTime(2025, 6, 20), 6),   // after "today" one year ago
                Tx("CP1|1", new DateTime(2025, 11, 1), 30),  // after "today" one year ago
                Tx("CP1|1", new DateTime(2026, 2, 1), 21),
            };

            StatisticsResult result = StatisticsCalculator.Calculate(transactions, Filter(2026));

            Assert.Equal(10, result.PreviousYear[5]);
            Assert.Equal(30, result.PreviousYear[10]);
            Assert.Equal(14, result.PreviousSamePeriod!.Energy);
            Assert.Equal(50, result.ChangePercent!.Value, 3);
            Assert.Equal(6, result.ElapsedUnits);
        }

        [Fact]
        public void PastYear_ComparesWholeYear_FutureYearHasNoElapsedMonths()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2024, 12, 1), 10),
                Tx("CP1|1", new DateTime(2025, 12, 1), 5),
            };

            StatisticsResult past = StatisticsCalculator.Calculate(transactions, Filter(2025));
            StatisticsResult future = StatisticsCalculator.Calculate(transactions, Filter(2027));

            Assert.Equal(10, past.PreviousSamePeriod!.Energy);
            Assert.Equal(-50, past.ChangePercent!.Value, 3);
            Assert.Equal(12, past.ElapsedUnits);
            Assert.Equal(0, future.ElapsedUnits);
            Assert.Null(future.PreviousSamePeriod);
        }

        [Fact]
        public void Month_SumsPerDay_LeapDayOfPreviousYearInLastDay()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2025, 2, 3, 8, 0, 0), 12),
                Tx("CP1|1", new DateTime(2025, 2, 3, 19, 0, 0), 3),
                Tx("CP1|1", new DateTime(2024, 2, 29, 19, 0, 0), 9),
            };
            StatisticsFilter filter = Filter(2025);
            filter.Month = 2;

            StatisticsResult result = StatisticsCalculator.Calculate(transactions, filter);

            Assert.Equal(28, result.Rows.Count);
            Assert.Equal(15, result.Rows[2].Total.Energy);
            Assert.Equal(2, result.Rows[2].Total.Sessions);
            Assert.Equal(9, result.PreviousYear[27]);
            Assert.Equal(28, result.ElapsedUnits);
        }

        [Fact]
        public void Series_FromAllYears_YearsOverview()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2024, 5, 1), 10),
                Tx("CP1|2", new DateTime(2026, 5, 1), 20),
            };

            StatisticsResult result = StatisticsCalculator.Calculate(transactions, Filter(2026));

            // stable colors: the series without data in the selected year is still listed
            Assert.Equal(2, result.Series.Count);
            Assert.Equal(new[] { 2024, 2026 }, result.Years.Select(y => y.Number));
            Assert.Equal(10, result.Years[0].Value("CP1|1")!.Energy);
        }

        [Fact]
        public void PlugTime_And_MeterDecreased()
        {
            List<StatisticsTransaction> transactions = new()
            {
                Tx("CP1|1", new DateTime(2026, 4, 1, 18, 0, 0), 10, hours: 3),
                Tx("CP1|1", new DateTime(2026, 4, 2, 18, 0, 0), 0, hours: 1.5, meterDecreased: true),
            };

            StatisticsResult result = StatisticsCalculator.Calculate(transactions, Filter(2026));

            Assert.Equal(TimeSpan.FromHours(4.5), result.Total.PlugTime);
            Assert.Equal(1, result.MeterDecreasedCount);
            Assert.Equal(2, result.Total.Sessions);
        }

        private static StatisticsFilter Filter(int year) => new StatisticsFilter() { Year = year, NowLocal = Now };

        private static StatisticsTransaction Tx(string connector, DateTime start, double energy, string tag = "A", string group = "", double hours = 2, bool meterDecreased = false) =>
            new StatisticsTransaction()
            {
                ConnectorKey = connector,
                ConnectorName = connector.Replace('|', ':'),
                TagKey = tag,
                TagName = "Tag " + tag,
                GroupKey = group,
                GroupName = string.IsNullOrEmpty(group) ? "(none)" : group,
                StartLocal = start,
                StopLocal = start.AddHours(hours),
                Energy = energy,
                MeterDecreased = meterDecreased
            };
    }
}
