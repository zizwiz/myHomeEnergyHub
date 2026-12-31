using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;

namespace myHomeEnergyHub.Data
{
    public static class FoxEssCompleteness
    {
        private class SolarRecord
        {
            public DateTime Date { get; set; }
            public string Dimension { get; set; }
            public string Period { get; set; }
        }

        private static List<SolarRecord> LoadRecords()
        {
            var records = new List<SolarRecord>();

            using (var conn = new SQLiteConnection(
                       "Data Source=" + Database.DbPath))
            {
                conn.Open();

                string sql = @"
                    SELECT date, dimension, period
                    FROM SolarData";

                using (var cmd = new SQLiteCommand(sql, conn))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        records.Add(new SolarRecord
                        {
                            Date = DateTime.ParseExact(
                                reader["date"].ToString(),
                                "yyyy-MM-dd",
                                CultureInfo.InvariantCulture),

                            Dimension =
                                reader["dimension"].ToString(),

                            Period =
                                reader["period"].ToString()
                        });
                    }
                }
            }

            return records;
        }

        public static FoxEssSnapshot LoadSnapshot()
        {
            var records = LoadRecords();

            var snapshot = new FoxEssSnapshot();

            foreach (var record in records)
            {
                string dimension = record.Dimension.Trim().ToLowerInvariant();

                if (dimension == "day")
                {
                    snapshot.Daily.Add(record.Date.Date);
                }
                else if (dimension == "month")
                {
                    snapshot.Monthly.Add(
                        new DateTime(
                            record.Date.Year,
                            record.Date.Month,
                            1));
                }
                else if (dimension == "year")
                {
                    snapshot.Annual.Add(record.Date.Year);
                }
            }

            return snapshot;
        }

        public static bool HasDailyReport(FoxEssSnapshot snapshot, DateTime date)
        {
            return snapshot.Daily.Contains(date.Date);
        }

        public static bool HasMonthlyReport(FoxEssSnapshot snapshot, DateTime date)
        {
            DateTime month = new DateTime(date.Year, date.Month, 1);

            return snapshot.Monthly.Contains(month);
        }

        public static bool HasAnnualReport(FoxEssSnapshot snapshot, int year)
        {
            return snapshot.Annual.Contains(year);
        }
    }
}