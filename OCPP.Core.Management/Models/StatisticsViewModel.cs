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

using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using OCPP.Core.Management.Statistics;

namespace OCPP.Core.Management.Models
{
    public class StatisticsViewModel
    {
        public StatisticsFilter Filter { get; set; }
        public StatisticsResult Result { get; set; }

        /// <summary>Current year (no navigation into the future)</summary>
        public int CurrentYear { get; set; }

        /// <summary>Selectable connectors, tags and groups (key => name), only items with transactions</summary>
        public List<StatisticsSeries> ConnectorOptions { get; set; } = new List<StatisticsSeries>();
        public List<StatisticsSeries> TagOptions { get; set; } = new List<StatisticsSeries>();
        public List<StatisticsSeries> GroupOptions { get; set; } = new List<StatisticsSeries>();

        /// <summary>
        /// Query string with the current filters and the given period (for navigation and exports)
        /// </summary>
        public string Query(int year, int? month)
        {
            StringBuilder query = new StringBuilder();
            query.Append("year=").Append(year);
            if (month.HasValue) query.Append("&month=").Append(month.Value);
            query.Append("&split=").Append(Filter.Split);
            Append(query, "cp", Filter.Connectors);
            Append(query, "tag", Filter.Tags);
            Append(query, "grp", Filter.Groups);
            return query.ToString();
        }

        private static void Append(StringBuilder query, string name, IEnumerable<string> values)
        {
            foreach (string value in values.OrderBy(v => v))
            {
                query.Append('&').Append(name).Append('=').Append(UrlEncoder.Default.Encode(value ?? string.Empty));
            }
        }
    }
}
