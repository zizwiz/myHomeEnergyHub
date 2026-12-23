using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;

namespace myHomeEnergyHub.Data
{
    public static class MissingReadingStorage
    {
        public static int SaveReadings(
            MissingReadingFinder.ReadingType type,
            IEnumerable<ConsumptionItem> readings)
        {
            string table;
            string column;

            switch (type)
            {
                case MissingReadingFinder.ReadingType.ElectricityImport:
                    table = "ElectricityConsumption";
                    column = "import";
                    break;

                case MissingReadingFinder.ReadingType.ElectricityExport:
                    table = "ElectricityConsumption";
                    column = "export";
                    break;

                case MissingReadingFinder.ReadingType.Gas:
                    table = "GasConsumption";
                    column = "consumption";
                    break;

                default:
                    throw new ArgumentException(
                        "Unknown reading type.");
            }

            int saved = 0;

            using (var conn = new SQLiteConnection(
                "Data Source=" + Database.DbPath))
            {
                conn.Open();

                using (var transaction = conn.BeginTransaction())
                {
                    // Map actual UTC timestamps to their existing
                    // database primary keys.
                    var existing =
                        new Dictionary<DateTime, string>();

                    string selectSql =
                        "SELECT interval_start FROM " + table;

                    using (var cmd = new SQLiteCommand(
                        selectSql, conn, transaction))
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            string storedKey =
                                reader["interval_start"].ToString();

                            DateTimeOffset timestamp =
                                DateTimeOffset.Parse(
                                    storedKey,
                                    CultureInfo.InvariantCulture);

                            DateTime utc = timestamp.UtcDateTime;

                            if (existing.ContainsKey(utc))
                            {
                                throw new InvalidOperationException(
                                    "Duplicate UTC interval found in " +
                                    table + ": " + utc.ToString("o"));
                            }

                            existing.Add(utc, storedKey);
                        }
                    }

                    foreach (var reading in readings)
                    {
                        DateTime utc = ToUtc(
                            reading.interval_start);

                        string storedKey;

                        if (existing.TryGetValue(utc, out storedKey))
                        {
                            // Only update the column we are recovering.
                            // Never replace a non-null value.
                            string updateSql =
                                "UPDATE " + table +
                                " SET \"" + column + "\" = @value" +
                                " WHERE interval_start = @start" +
                                " AND \"" + column + "\" IS NULL";

                            using (var cmd = new SQLiteCommand(
                                updateSql, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue(
                                    "@value", reading.consumption);

                                cmd.Parameters.AddWithValue(
                                    "@start", storedKey);

                                saved += cmd.ExecuteNonQuery();
                            }
                        }
                        else
                        {
                            // Insert a new interval using one
                            // standard UTC timestamp format.
                            storedKey = utc.ToString("o");

                            DateTime endUtc =
                                ToUtc(reading.interval_end);

                            string insertSql;

                            if (type ==
                                MissingReadingFinder.ReadingType.Gas)
                            {
                                insertSql = @"
                                    INSERT INTO GasConsumption
                                    (interval_start, interval_end,
                                     consumption)
                                    VALUES (@start, @end, @value)";
                            }
                            else
                            {
                                insertSql = @"
                                    INSERT INTO ElectricityConsumption
                                    (interval_start, interval_end,
                                     import, export)
                                    VALUES (@start, @end,
                                            @import, @export)";
                            }

                            using (var cmd = new SQLiteCommand(
                                insertSql, conn, transaction))
                            {
                                cmd.Parameters.AddWithValue(
                                    "@start", storedKey);

                                cmd.Parameters.AddWithValue(
                                    "@end", endUtc.ToString("o"));

                                if (type ==
                                    MissingReadingFinder.ReadingType.Gas)
                                {
                                    cmd.Parameters.AddWithValue(
                                        "@value", reading.consumption);
                                }
                                else
                                {
                                    cmd.Parameters.AddWithValue(
                                        "@import",
                                        type ==
                                        MissingReadingFinder.ReadingType
                                            .ElectricityImport
                                            ? (object)reading.consumption
                                            : DBNull.Value);

                                    cmd.Parameters.AddWithValue(
                                        "@export",
                                        type ==
                                        MissingReadingFinder.ReadingType
                                            .ElectricityExport
                                            ? (object)reading.consumption
                                            : DBNull.Value);
                                }

                                saved += cmd.ExecuteNonQuery();
                            }

                            existing.Add(utc, storedKey);
                        }
                    }

                    transaction.Commit();
                }
            }

            return saved;
        }

        private static DateTime ToUtc(DateTime date)
        {
            if (date.Kind == DateTimeKind.Utc)
                return date;

            if (date.Kind == DateTimeKind.Local)
                return date.ToUniversalTime();

            throw new ArgumentException(
                "Reading timestamp has no timezone. " +
                "Cannot safely determine its UTC time.");
        }
    }
}