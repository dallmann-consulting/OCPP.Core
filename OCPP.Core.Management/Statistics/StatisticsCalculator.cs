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
using System.Linq;

namespace OCPP.Core.Management.Statistics
{
    /// <summary>
    /// Aggregates completed transactions for the statistics page.
    /// A transaction counts in the month/day (local time) in which it started.
    /// </summary>
    public static class StatisticsCalculator
    {
        public static StatisticsResult Calculate(IEnumerable<StatisticsTransaction> transactions, StatisticsFilter filter)
        {
            List<StatisticsTransaction> rows = transactions
                .Where(t => Matches(filter.Connectors, t.ConnectorKey) &&
                            Matches(filter.Tags, t.TagKey) &&
                            Matches(filter.Groups, t.GroupKey))
                .ToList();

            Func<StatisticsTransaction, string> seriesKey = SeriesKey(filter.Split);
            Func<StatisticsTransaction, string> seriesName = SeriesName(filter.Split);

            DateTime from = filter.Month.HasValue ? new DateTime(filter.Year, filter.Month.Value, 1) : new DateTime(filter.Year, 1, 1);
            DateTime to = filter.Month.HasValue ? from.AddMonths(1) : from.AddYears(1);
            int units = filter.Month.HasValue ? DateTime.DaysInMonth(filter.Year, filter.Month.Value) : 12;
            int Unit(DateTime start) => Math.Min(filter.Month.HasValue ? start.Day : start.Month, units);

            StatisticsResult result = new StatisticsResult() { From = from, To = to };

            result.Series = rows
                .GroupBy(seriesKey)
                .Select(g => new StatisticsSeries() { Key = g.Key, Name = seriesName(g.First()) })
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(s => s.Key, StringComparer.Ordinal)
                .ToList();

            // period: per month or day
            result.Rows = Enumerable.Range(1, units).Select(n => new StatisticsRow() { Number = n }).ToList();
            foreach (StatisticsTransaction t in rows.Where(t => t.StartLocal >= from && t.StartLocal < to))
            {
                StatisticsRow row = result.Rows[Unit(t.StartLocal) - 1];
                AddTo(row, seriesKey(t), t);
                result.Total.Add(t);
                if (t.MeterDecreased) result.MeterDecreasedCount++;
            }

            // previous year: complete months/days for the chart
            result.PreviousYear = Enumerable.Repeat(0.0, units).ToList();
            DateTime previousFrom = from.AddYears(-1);
            DateTime previousTo = to.AddYears(-1);
            foreach (StatisticsTransaction t in rows.Where(t => t.StartLocal >= previousFrom && t.StartLocal < previousTo))
            {
                result.PreviousYear[Unit(t.StartLocal) - 1] += t.Energy;
            }

            // comparison: same period of the previous year (a running period only up to now)
            if (from <= filter.NowLocal)
            {
                DateTime cutoff = (to > filter.NowLocal) ? filter.NowLocal : to;
                List<StatisticsTransaction> previous = rows
                    .Where(t => t.StartLocal >= previousFrom && t.StartLocal < cutoff.AddYears(-1))
                    .ToList();
                if (previous.Count > 0)
                {
                    result.PreviousSamePeriod = new StatisticsCell();
                    previous.ForEach(result.PreviousSamePeriod.Add);
                }
            }

            if (to <= filter.NowLocal) result.ElapsedUnits = units;
            else if (from > filter.NowLocal) result.ElapsedUnits = 0;
            else result.ElapsedUnits = filter.Month.HasValue ? filter.NowLocal.Day : filter.NowLocal.Month;

            // all years
            result.Years = rows
                .GroupBy(t => t.StartLocal.Year)
                .OrderBy(g => g.Key)
                .Select(g =>
                {
                    StatisticsRow year = new StatisticsRow() { Number = g.Key };
                    foreach (StatisticsTransaction t in g) AddTo(year, seriesKey(t), t);
                    return year;
                })
                .ToList();

            return result;
        }

        private static bool Matches(ISet<string> filter, string key) => filter == null || filter.Count == 0 || filter.Contains(key ?? string.Empty);

        private static void AddTo(StatisticsRow row, string key, StatisticsTransaction t)
        {
            if (!row.Values.TryGetValue(key, out StatisticsCell cell))
            {
                cell = new StatisticsCell();
                row.Values[key] = cell;
            }
            cell.Add(t);
            row.Total.Add(t);
        }

        private static Func<StatisticsTransaction, string> SeriesKey(StatisticsSplit split) => split switch
        {
            StatisticsSplit.Tag => t => t.TagKey ?? string.Empty,
            StatisticsSplit.Group => t => t.GroupKey ?? string.Empty,
            _ => t => t.ConnectorKey ?? string.Empty
        };

        private static Func<StatisticsTransaction, string> SeriesName(StatisticsSplit split) => split switch
        {
            StatisticsSplit.Tag => t => t.TagName,
            StatisticsSplit.Group => t => t.GroupName,
            _ => t => t.ConnectorName
        };
    }
}
