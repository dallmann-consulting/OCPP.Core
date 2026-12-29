/*
 * OCPP.Core - https://github.com/dallmann-consulting/OCPP.Core
 * Copyright (C) 2020-2026 dallmann consulting GmbH.
 * All Rights Reserved.
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <https://www.gnu.org/licenses/>.
 */

using System;
using System.Collections.Generic;

namespace OCPP.Core.Management.Statistics
{
    /// <summary>
    /// What the series (stacks in the chart, columns in the tables) are
    /// </summary>
    public enum StatisticsSplit
    {
        Connector,
        Tag,
        Group
    }

    /// <summary>
    /// A completed transaction prepared for the statistics (names already resolved, times in local time)
    /// </summary>
    public class StatisticsTransaction
    {
        public string ConnectorKey { get; set; }
        public string ConnectorName { get; set; }
        public string TagKey { get; set; }
        public string TagName { get; set; }
        public string GroupKey { get; set; }
        public string GroupName { get; set; }
        public DateTime StartLocal { get; set; }
        public DateTime StopLocal { get; set; }

        /// <summary>Energy for sums in kWh (a decreased meter counts as 0)</summary>
        public double Energy { get; set; }

        /// <summary>The meter at the end was smaller than at the start (counted as 0)</summary>
        public bool MeterDecreased { get; set; }
    }

    /// <summary>
    /// Period and filters of the statistics. Empty filter sets = all.
    /// </summary>
    public class StatisticsFilter
    {
        public int Year { get; set; }

        /// <summary>null = whole year (values per month), otherwise one month (values per day)</summary>
        public int? Month { get; set; }

        public StatisticsSplit Split { get; set; } = StatisticsSplit.Connector;
        public ISet<string> Connectors { get; set; } = new HashSet<string>();
        public ISet<string> Tags { get; set; } = new HashSet<string>();
        public ISet<string> Groups { get; set; } = new HashSet<string>();

        /// <summary>Current local time (for the comparison of a running period)</summary>
        public DateTime NowLocal { get; set; }
    }

    /// <summary>
    /// Sums of a set of transactions
    /// </summary>
    public class StatisticsCell
    {
        public double Energy { get; set; }
        public int Sessions { get; set; }

        /// <summary>Time from start to end of the transactions (plugged in, not only charging)</summary>
        public TimeSpan PlugTime { get; set; }

        public void Add(StatisticsTransaction t)
        {
            Energy += t.Energy;
            Sessions++;
            TimeSpan duration = t.StopLocal - t.StartLocal;
            if (duration > TimeSpan.Zero) PlugTime += duration;
        }
    }

    public class StatisticsSeries
    {
        public string Key { get; set; }
        public string Name { get; set; }
    }

    /// <summary>
    /// One row of a table: a month or day of the period, or a year
    /// </summary>
    public class StatisticsRow
    {
        /// <summary>Month (1-12), day (1-31) or year</summary>
        public int Number { get; set; }
        public StatisticsCell Total { get; set; } = new StatisticsCell();

        /// <summary>Sums per series key (only series with data)</summary>
        public Dictionary<string, StatisticsCell> Values { get; set; } = new Dictionary<string, StatisticsCell>();

        public StatisticsCell Value(string seriesKey) => Values.TryGetValue(seriesKey, out StatisticsCell cell) ? cell : null;
    }

    public class StatisticsResult
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }

        /// <summary>Series with data in any year (stable colors when changing the year)</summary>
        public List<StatisticsSeries> Series { get; set; } = new List<StatisticsSeries>();

        /// <summary>Months of the year or days of the month</summary>
        public List<StatisticsRow> Rows { get; set; } = new List<StatisticsRow>();

        /// <summary>Totals of the previous year per month/day (same index as <see cref="Rows"/>)</summary>
        public List<double> PreviousYear { get; set; } = new List<double>();

        public StatisticsCell Total { get; set; } = new StatisticsCell();

        /// <summary>The previous year over the same period (for a running period only up to the same day). null = no data.</summary>
        public StatisticsCell PreviousSamePeriod { get; set; }

        /// <summary>Months/days of the period that have started (for the averages)</summary>
        public int ElapsedUnits { get; set; }

        public int MeterDecreasedCount { get; set; }

        /// <summary>All years with data</summary>
        public List<StatisticsRow> Years { get; set; } = new List<StatisticsRow>();

        /// <summary>Change against <see cref="PreviousSamePeriod"/> in percent (null without comparison)</summary>
        public double? ChangePercent =>
            (PreviousSamePeriod != null && PreviousSamePeriod.Energy > 0) ? (Total.Energy - PreviousSamePeriod.Energy) / PreviousSamePeriod.Energy * 100 : null;
    }
}
