using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;

namespace myHomeEnergyHub.Data
{
    public static class MissingReadingFinder
    {
        public enum ReadingType
        {
            ElectricityImport,
            ElectricityExport,
            Gas
        }

        public static ReadingSnapshot LoadSnapshot(
            DateTime fromUtc,
            DateTime toUtc)
        {
            if (fromUtc.Kind != DateTimeKind.Utc ||
                toUtc.Kind != DateTimeKind.Utc ||
                toUtc <= fromUtc)
            {
                throw new ArgumentException(
                    "Invalid UTC date range.");
            }

            var snapshot = new ReadingSnapshot();

            using (var conn = new SQLiteConnection(
                "Data Source=" + Database.DbPath))
            {
                conn.Open();

                // Electricity import and export
                using (var cmd = new SQLiteCommand(
                    @"SELECT interval_start, import, export
                      FROM ElectricityConsumption", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DateTime utc = ParseUtc(
                            reader["interval_start"].ToString());

                        if (utc < fromUtc || utc >= toUtc)
                            continue;

                        if (reader["import"] != DBNull.Value)
                            snapshot.Import.Add(utc);

                        if (reader["export"] != DBNull.Value)
                            snapshot.Export.Add(utc);
                    }
                }

                // Gas
                using (var cmd = new SQLiteCommand(
                    @"SELECT interval_start, consumption
                      FROM GasConsumption", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DateTime utc = ParseUtc(
                            reader["interval_start"].ToString());

                        if (utc < fromUtc || utc >= toUtc)
                            continue;

                        if (reader["consumption"] != DBNull.Value)
                            snapshot.Gas.Add(utc);
                    }
                }
            }

            return snapshot;
        }

        private static DateTime ParseUtc(string text)
        {
            DateTimeOffset timestamp =
                DateTimeOffset.Parse(
                    text,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None);

            return timestamp.UtcDateTime;
        }

        public static List<MissingPeriod> FindMissing(
            ReadingSnapshot snapshot,
            ReadingType type,
            DateTime fromUtc,
            DateTime toUtc)
        {
            HashSet<DateTime> existing;

            switch (type)
            {
                case ReadingType.ElectricityImport:
                    existing = snapshot.Import;
                    break;

                case ReadingType.ElectricityExport:
                    existing = snapshot.Export;
                    break;

                case ReadingType.Gas:
                    existing = snapshot.Gas;
                    break;

                default:
                    throw new ArgumentException(
                        "Unknown reading type.");
            }

            var missing = new List<MissingPeriod>();

            MissingPeriod current = null;

            for (DateTime time = fromUtc;
                 time < toUtc;
                 time = time.AddMinutes(30))
            {
                if (!existing.Contains(time))
                {
                    if (current == null)
                    {
                        current = new MissingPeriod
                        {
                            FromUtc = time,
                            ToUtc = time.AddMinutes(30),
                            MissingCount = 1
                        };
                    }
                    else
                    {
                        current.ToUtc = time.AddMinutes(30);
                        current.MissingCount++;
                    }
                }
                else if (current != null)
                {
                    missing.Add(current);
                    current = null;
                }

            }

            if (current != null)
                missing.Add(current);

            return missing;
        }
    }
}
