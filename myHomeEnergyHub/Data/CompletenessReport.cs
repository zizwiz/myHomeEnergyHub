using System;
using System.Collections.Generic;
using System.Linq;

namespace myHomeEnergyHub.Data
{
    public static class CompletenessReport
    {
        public static List<CompletenessReportRow> Generate(
            DateTime fromUtc,
            DateTime toUtc)
        {
            var report = new List<CompletenessReportRow>();

            var snapshot = MissingReadingFinder.LoadSnapshot(fromUtc, toUtc);

            var foxSnapshot = FoxEssCompleteness.LoadSnapshot();


            if (fromUtc.Kind != DateTimeKind.Utc ||
                toUtc.Kind != DateTimeKind.Utc)
            {
                throw new ArgumentException(
                    "Report dates must be UTC.");
            }

            if (toUtc <= fromUtc)
                return report;

            TimeZoneInfo uk =
                TimeZoneInfo.FindSystemTimeZoneById(
                    "GMT Standard Time");

            // Find the UK calendar date containing the start.
            DateTime localStart =
                TimeZoneInfo.ConvertTimeFromUtc(fromUtc, uk);

            DateTime day = localStart.Date;

            while (true)
            {
                DateTime nextDay = day.AddDays(1);

                // Convert each UK midnight separately.
                // This handles GMT/BST clock changes.
                DateTime dayStartUtc =
                    TimeZoneInfo.ConvertTimeToUtc(
                        DateTime.SpecifyKind(
                            day, DateTimeKind.Unspecified), uk);

                DateTime dayEndUtc =
                    TimeZoneInfo.ConvertTimeToUtc(
                        DateTime.SpecifyKind(
                            nextDay, DateTimeKind.Unspecified), uk);

                if (dayStartUtc >= toUtc)
                    break;

                DateTime rangeStart =
                    dayStartUtc < fromUtc ? fromUtc : dayStartUtc;

                DateTime rangeEnd =
                    dayEndUtc > toUtc ? toUtc : dayEndUtc;

                if (rangeEnd > rangeStart)
                {
                    int expected = (int)(
                        (rangeEnd - rangeStart).TotalMinutes / 30);

                    int importMissing =
                        MissingReadingFinder.FindMissing(
                                snapshot,
                                MissingReadingFinder.ReadingType.ElectricityImport,
                                rangeStart,
                                rangeEnd)
                            .Sum(p => p.MissingCount);

                    int exportMissing =
                        MissingReadingFinder.FindMissing(
                                snapshot,
                                MissingReadingFinder.ReadingType.ElectricityExport,
                                rangeStart,
                                rangeEnd)
                            .Sum(p => p.MissingCount);

                    int gasMissing =
                        MissingReadingFinder.FindMissing(
                                snapshot,
                                MissingReadingFinder.ReadingType.Gas,
                                rangeStart,
                                rangeEnd)
                            .Sum(p => p.MissingCount);

                    string status;

                    if (importMissing == 0 &&
                        exportMissing == 0 &&
                        gasMissing == 0)
                    {
                        status = "Complete";
                    }
                    else if (importMissing == expected &&
                             exportMissing == expected &&
                             gasMissing == expected)
                    {
                        status = "No Data";
                    }
                    else
                    {
                        status = "Incomplete";
                    }
                    
                    report.Add(new CompletenessReportRow
                    {
                        Date = day,
                        Expected = expected,
                        ImportMissing = importMissing,
                        ExportMissing = exportMissing,
                        GasMissing = gasMissing,
                        SolarDaily =
                            FoxEssCompleteness.HasDailyReport(foxSnapshot, day) ? "Available" : "Missing",
                        SolarMonthly =
                            FoxEssCompleteness.HasMonthlyReport(foxSnapshot, day) ? "Available" : "Missing",
                        SolarAnnual =
                            FoxEssCompleteness.HasAnnualReport(foxSnapshot, day.Year) ? "Available" : "Missing",

                        Status = status
                    });
                }

                day = nextDay;
            }
            
            return report;
        }
    }
}