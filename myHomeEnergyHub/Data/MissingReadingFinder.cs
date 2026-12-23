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

        public static List<MissingPeriod> FindMissing(
            ReadingType type,
            DateTime fromUtc,
            DateTime toUtc)
        {
            if (fromUtc.Kind != DateTimeKind.Utc ||
                toUtc.Kind != DateTimeKind.Utc)
            {
                throw new ArgumentException(
                    "Dates must be supplied in UTC.");
            }

            if (toUtc <= fromUtc)
                throw new ArgumentException("Invalid date range.");

            var existing = new HashSet<DateTime>();

            string sql;

            switch (type)
            {
                case ReadingType.ElectricityImport:
                    sql = @"SELECT interval_start
                            FROM ElectricityConsumption
                            WHERE import IS NOT NULL";
                    break;

                case ReadingType.ElectricityExport:
                    sql = @"SELECT interval_start
                            FROM ElectricityConsumption
                            WHERE export IS NOT NULL";
                    break;

                case ReadingType.Gas:
                    sql = @"SELECT interval_start
                            FROM GasConsumption
                            WHERE consumption IS NOT NULL";
                    break;

                default:
                    throw new ArgumentException(
                        "Unsupported reading type.");
            }

            using (var conn = new SQLiteConnection(
                "Data Source=" + Database.DbPath))
            {
                conn.Open();

                using (var cmd = new SQLiteCommand(sql, conn))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string text =
                            reader["interval_start"].ToString();

                        DateTimeOffset timestamp;

                        if (!DateTimeOffset.TryParse(
                            text,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out timestamp))
                        {
                            throw new FormatException(
                                "Invalid stored timestamp: " + text);
                        }

                        existing.Add(timestamp.UtcDateTime);
                    }
                }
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
