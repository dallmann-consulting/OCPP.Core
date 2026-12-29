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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OCPP.Core.Database;
using OCPP.Core.Management.Models;
using OCPP.Core.Management.Statistics;

namespace OCPP.Core.Management.Controllers
{
    public partial class HomeController : BaseController
    {
        /// <summary>
        /// Charged energy per month/day and per year, split by connector, tag or tag group (administrators only)
        /// </summary>
        [Authorize]
        public IActionResult Statistics(int? year, int? month, string split, List<string> cp, List<string> tag, List<string> grp)
        {
            if (!IsStatisticsAllowed()) return RedirectToAction("Error", new { Id = "" });

            try
            {
                return View(BuildStatistics(year, month, split, cp, tag, grp));
            }
            catch (Exception exp)
            {
                Logger.LogError(exp, "Statistics: Error loading transactions from database");
                TempData["ErrMessage"] = exp.Message;
                return RedirectToAction("Error", new { Id = "" });
            }
        }

        [Authorize]
        public IActionResult StatisticsCsv(int? year, int? month, string split, List<string> cp, List<string> tag, List<string> grp)
        {
            if (!IsStatisticsAllowed()) return RedirectToAction("Error", new { Id = "" });

            try
            {
                StatisticsViewModel model = BuildStatistics(year, month, split, cp, tag, grp);
                StatisticsResult result = model.Result;

                StringBuilder csv = new StringBuilder();
                csv.Append(EscapeCsvValue(StatisticsUnitHeader(model), DefaultCSVSeparator));
                foreach (StatisticsSeries series in result.Series)
                {
                    csv.Append(DefaultCSVSeparator).Append(EscapeCsvValue(series.Name, DefaultCSVSeparator));
                }
                csv.Append(DefaultCSVSeparator).Append(EscapeCsvValue(_localizer["StatisticsTotal"].Value, DefaultCSVSeparator));
                csv.AppendLine();

                foreach (StatisticsRow row in result.Rows)
                {
                    csv.Append(EscapeCsvValue(StatisticsUnitName(model, row.Number), DefaultCSVSeparator));
                    foreach (StatisticsSeries series in result.Series)
                    {
                        csv.Append(DefaultCSVSeparator).Append(Math.Round(row.Value(series.Key)?.Energy ?? 0, 3));
                    }
                    csv.Append(DefaultCSVSeparator).Append(Math.Round(row.Total.Energy, 3));
                    csv.AppendLine();
                }

                string fileName = $"Statistics_{StatisticsPeriodFileName(model)}_{DateTime.Now:yyyyMMddHHmmss}.csv";
                return File(Encoding.GetEncoding("ISO-8859-1").GetBytes(csv.ToString()), "text/csv", fileName);
            }
            catch (Exception exp)
            {
                Logger.LogError(exp, "Statistics: Error generating CSV");
                TempData["ErrMessage"] = exp.Message;
                return RedirectToAction("Error", new { Id = "" });
            }
        }

        [Authorize]
        public IActionResult StatisticsXlsx(int? year, int? month, string split, List<string> cp, List<string> tag, List<string> grp)
        {
            if (!IsStatisticsAllowed()) return RedirectToAction("Error", new { Id = "" });

            try
            {
                StatisticsViewModel model = BuildStatistics(year, month, split, cp, tag, grp);
                using XLWorkbook workbook = new XLWorkbook();
                AddStatisticsSheet(workbook, _localizer["StatisticsSheetEnergy"].Value, model, cell => Math.Round(cell?.Energy ?? 0, 3));
                AddStatisticsSheet(workbook, _localizer["StatisticsSheetSessions"].Value, model, cell => cell?.Sessions ?? 0);

                using MemoryStream stream = new MemoryStream();
                workbook.SaveAs(stream);
                string fileName = $"Statistics_{StatisticsPeriodFileName(model)}_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
                return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception exp)
            {
                Logger.LogError(exp, "Statistics: Error generating XLSX");
                TempData["ErrMessage"] = exp.Message;
                return RedirectToAction("Error", new { Id = "" });
            }
        }

        private bool IsStatisticsAllowed()
        {
            if (User != null && !User.IsInRole(Constants.AdminRoleName))
            {
                Logger.LogWarning("Statistics: Request by non-administrator: {0}", User?.Identity?.Name);
                TempData["ErrMsgKey"] = "AccessDenied";
                return false;
            }
            return true;
        }

        private void AddStatisticsSheet(XLWorkbook workbook, string sheetName, StatisticsViewModel model, Func<StatisticsCell, double> value)
        {
            StatisticsResult result = model.Result;
            IXLWorksheet worksheet = workbook.Worksheets.Add(sheetName);

            worksheet.Cell(1, 1).Value = StatisticsUnitHeader(model);
            int column = 2;
            foreach (StatisticsSeries series in result.Series)
            {
                worksheet.Cell(1, column++).Value = series.Name;
            }
            worksheet.Cell(1, column).Value = _localizer["StatisticsTotal"].Value;
            worksheet.Row(1).Style.Font.Bold = true;

            int rowNumber = 2;
            foreach (StatisticsRow row in result.Rows)
            {
                worksheet.Cell(rowNumber, 1).Value = StatisticsUnitName(model, row.Number);
                column = 2;
                foreach (StatisticsSeries series in result.Series)
                {
                    worksheet.Cell(rowNumber, column++).Value = value(row.Value(series.Key));
                }
                worksheet.Cell(rowNumber, column).Value = value(row.Total);
                rowNumber++;
            }
            worksheet.Columns().AdjustToContents();
        }

        private string StatisticsUnitHeader(StatisticsViewModel model) =>
            model.Filter.Month.HasValue ? _localizer["StatisticsDay"].Value : _localizer["StatisticsMonth"].Value;

        private static string StatisticsUnitName(StatisticsViewModel model, int number) =>
            model.Filter.Month.HasValue
                ? new DateTime(model.Filter.Year, model.Filter.Month.Value, number).ToShortDateString()
                : CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(number);

        private static string StatisticsPeriodFileName(StatisticsViewModel model) =>
            model.Filter.Month.HasValue ? $"{model.Filter.Year}-{model.Filter.Month.Value:00}" : model.Filter.Year.ToString();

        /// <summary>
        /// Loads the completed transactions, resolves the names and calculates the statistics.
        /// Counting rules as in the charge report: running transactions and transactions without tag and energy are not counted,
        /// a decreased meter counts as 0, times in local (server) time.
        /// </summary>
        private StatisticsViewModel BuildStatistics(int? year, int? month, string split, List<string> cp, List<string> tag, List<string> grp)
        {
            DateTime now = DateTime.Now;

            // names of charge points, connectors and tags
            Dictionary<string, string> chargePointNames = DbContext.ChargePoints.AsNoTracking()
                .Select(c => new { c.ChargePointId, c.Name })
                .ToList()
                .ToDictionary(c => c.ChargePointId, c => string.IsNullOrWhiteSpace(c.Name) ? c.ChargePointId : c.Name);
            var connectors = DbContext.ConnectorStatuses.AsNoTracking()
                .Select(cs => new { cs.ChargePointId, cs.ConnectorId, cs.ConnectorName })
                .ToList();
            Dictionary<string, int> connectorCount = connectors.GroupBy(cs => cs.ChargePointId).ToDictionary(g => g.Key, g => g.Count());
            Dictionary<string, string> connectorNames = connectors
                .Where(cs => !string.IsNullOrWhiteSpace(cs.ConnectorName))
                .ToDictionary(cs => ConnectorKey(cs.ChargePointId, cs.ConnectorId), cs => cs.ConnectorName);
            Dictionary<string, ChargeTag> chargeTags = DbContext.ChargeTags.AsNoTracking()
                .ToList()
                .GroupBy(t => t.TagId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            // completed transactions (only the needed columns)
            var transactions = DbContext.Transactions.AsNoTracking()
                .Where(t => t.StopTime != null && t.MeterStop != null)
                .Select(t => new { t.ChargePointId, t.ConnectorId, t.StartTagId, t.StartResult, t.StartTime, t.StopTime, t.MeterStart, t.MeterStop })
                .ToList();

            string noGroup = _localizer["StatisticsNoGroup"].Value;
            List<StatisticsTransaction> rows = new List<StatisticsTransaction>();
            foreach (var t in transactions)
            {
                if (TransactionDisplay.IsEmptyTransactionWithoutTag(new Transaction() { StartTagId = t.StartTagId, MeterStart = t.MeterStart, MeterStop = t.MeterStop }))
                    continue;

                string connectorKey = ConnectorKey(t.ChargePointId, t.ConnectorId);
                if (!connectorNames.TryGetValue(connectorKey, out string connectorName))
                {
                    string chargePointName = chargePointNames.TryGetValue(t.ChargePointId, out string name) ? name : t.ChargePointId;
                    connectorName = (connectorCount.TryGetValue(t.ChargePointId, out int count) && count > 1) || t.ConnectorId > 1
                        ? $"{chargePointName}:{t.ConnectorId}"
                        : chargePointName;
                }

                ChargeTag chargeTag = null;
                if (!string.IsNullOrWhiteSpace(t.StartTagId)) chargeTags.TryGetValue(t.StartTagId, out chargeTag);
                bool rejected = TransactionStatus.IsRejectedStartResult(t.StartResult);
                string groupKey = string.IsNullOrWhiteSpace(chargeTag?.ParentTagId) ? string.Empty : chargeTag.ParentTagId;

                rows.Add(new StatisticsTransaction()
                {
                    ConnectorKey = connectorKey,
                    ConnectorName = connectorName,
                    // the same tag with an accepted and a rejected start are different entries (as in the charge report)
                    TagKey = (t.StartTagId ?? string.Empty) + (rejected ? "|rejected" : string.Empty),
                    TagName = TransactionDisplay.StartTag(t.StartTagId, chargeTag?.TagName, t.StartResult, _sharedLocalizer),
                    GroupKey = groupKey,
                    GroupName = string.IsNullOrEmpty(groupKey) ? noGroup : groupKey,
                    // timestamps in the database are UTC
                    StartLocal = DateTime.SpecifyKind(t.StartTime, DateTimeKind.Utc).ToLocalTime(),
                    StopLocal = DateTime.SpecifyKind(t.StopTime.Value, DateTimeKind.Utc).ToLocalTime(),
                    Energy = TransactionDisplay.EnergyForSum(t.MeterStart, t.MeterStop),
                    MeterDecreased = TransactionDisplay.IsMeterDecreased(t.MeterStart, t.MeterStop)
                });
            }

            int selectedYear = (year.HasValue && year.Value >= 2000 && year.Value <= now.Year) ? year.Value : now.Year;
            StatisticsFilter filter = new StatisticsFilter()
            {
                Year = selectedYear,
                Month = (month.HasValue && month.Value >= 1 && month.Value <= 12) ? month : null,
                Split = Enum.TryParse(split, true, out StatisticsSplit splitValue) && Enum.IsDefined(splitValue) ? splitValue : StatisticsSplit.Connector,
                Connectors = ToSet(cp),
                Tags = ToSet(tag),
                Groups = ToSet(grp),
                NowLocal = now
            };

            return new StatisticsViewModel()
            {
                Filter = filter,
                Result = StatisticsCalculator.Calculate(rows, filter),
                CurrentYear = now.Year,
                ConnectorOptions = Options(rows, t => t.ConnectorKey, t => t.ConnectorName),
                TagOptions = Options(rows, t => t.TagKey, t => t.TagName),
                GroupOptions = Options(rows, t => t.GroupKey, t => t.GroupName)
            };
        }

        private static string ConnectorKey(string chargePointId, int connectorId) => $"{chargePointId}|{connectorId}";

        private static HashSet<string> ToSet(List<string> values) =>
            new HashSet<string>((values ?? new List<string>()).Select(v => v ?? string.Empty));

        private static List<StatisticsSeries> Options(List<StatisticsTransaction> rows, Func<StatisticsTransaction, string> key, Func<StatisticsTransaction, string> name) =>
            rows.GroupBy(key)
                .Select(g => new StatisticsSeries() { Key = g.Key, Name = name(g.First()) })
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
    }
}
