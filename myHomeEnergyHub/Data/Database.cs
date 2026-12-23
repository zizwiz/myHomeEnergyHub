using System;
using System.Data.SQLite;

namespace myHomeEnergyHub
{
    public static class Database
    {
        public static string DbPath =>
            System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "energy.db");

        public static OverwriteChoice overwriteMode = OverwriteChoice.Skip; // default



        public static void Initialize()
        {
            if (!System.IO.File.Exists(DbPath))
            {
                SQLiteConnection.CreateFile(DbPath);
            }

            using (var conn = new SQLiteConnection("Data Source=" + DbPath))
            {
                conn.Open();

                string sqlElectric = @"
                CREATE TABLE IF NOT EXISTS ElectricityConsumption (
                    interval_start TEXT PRIMARY KEY,
                    interval_end TEXT,
                    import REAL,
                    export REAL
                );
            ";

                string sqlGas = @"
                CREATE TABLE IF NOT EXISTS GasConsumption (
                    interval_start TEXT PRIMARY KEY,
                    interval_end TEXT,
                    consumption REAL
                );
            ";

                string sqlSolar = @"
                CREATE TABLE IF NOT EXISTS SolarData (
                    date TEXT,
                    period TEXT,
                    feedin REAL,
                    gridConsumption REAL,
                    chargeEnergy REAL,
                    dischargeEnergy REAL,
                    loads REAL,
                    pvEnergy REAL,
                    dimension TEXT,
                    PRIMARY KEY (date, period, dimension)
                );
            ";
                
                using (var cmd = new SQLiteCommand(sqlElectric, conn))
                    cmd.ExecuteNonQuery();

                using (var cmd = new SQLiteCommand(sqlGas, conn))
                    cmd.ExecuteNonQuery();

                using (var cmd = new SQLiteCommand(sqlSolar, conn))
                    cmd.ExecuteNonQuery();
            }
        }

        public static void InsertElectricity(CombinedConsumption item)
        {
            using (var conn = new SQLiteConnection("Data Source=" + DbPath))
            {
                conn.Open();

                // Check if row exists
                string checkSql = "SELECT COUNT(*) FROM ElectricityConsumption WHERE interval_start = @start";
                using (var checkCmd = new SQLiteCommand(checkSql, conn))
                {
                    checkCmd.Parameters.AddWithValue("@start", item.interval_start.ToString("o"));
                    long count = (long)checkCmd.ExecuteScalar();

                    if (count > 0)
                    {
                        if (overwriteMode == OverwriteChoice.SkipAll)
                            return;

                        if (overwriteMode == OverwriteChoice.OverwriteAll)
                            goto DoInsert;

                        // Ask user
                        using (var dlg = new FormOverwriteDialog(
                                   $"Data for {item.interval_start} already exists.\nWhat would you like to do?"))
                        {
                            dlg.ShowDialog();

                            overwriteMode = dlg.Choice;

                            if (overwriteMode == OverwriteChoice.Skip)
                                return;

                            if (overwriteMode == OverwriteChoice.SkipAll)
                                return;

                            // Overwrite or OverwriteAll both fall through to insert
                        }
                    }

                }

            // Insert or replace
            DoInsert:
                string insertSql = @"
            INSERT OR REPLACE INTO ElectricityConsumption
            (interval_start, interval_end, import, export)
            VALUES (@start, @end, @import, @export);
        ";

                using (var cmd = new SQLiteCommand(insertSql, conn))
                {
                    cmd.Parameters.AddWithValue("@start", item.interval_start.ToString("o"));
                    cmd.Parameters.AddWithValue("@end", item.interval_end.ToString("o"));
                    cmd.Parameters.AddWithValue("@import", (object)item.Import ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@export", (object)item.Export ?? DBNull.Value);

                    cmd.ExecuteNonQuery();
                }
            }
        }


        public static void InsertGas(ConsumptionItem item)
        {
            using (var conn = new SQLiteConnection("Data Source=" + DbPath))
            {
                conn.Open();

                string checkSql = "SELECT COUNT(*) FROM GasConsumption WHERE interval_start = @start";
                using (var checkCmd = new SQLiteCommand(checkSql, conn))
                {
                    checkCmd.Parameters.AddWithValue("@start", item.interval_start.ToString("o"));
                    long count = (long)checkCmd.ExecuteScalar();

                    if (count > 0)
                    {
                        if (overwriteMode == OverwriteChoice.SkipAll)
                            return;

                        if (overwriteMode == OverwriteChoice.OverwriteAll)
                            goto DoInsert;

                        using (var dlg = new FormOverwriteDialog(
                                   $"Gas data for {item.interval_start} already exists.\nWhat would you like to do?"))
                        {
                            dlg.ShowDialog();

                            overwriteMode = dlg.Choice;

                            if (overwriteMode == OverwriteChoice.Skip)
                                return;

                            if (overwriteMode == OverwriteChoice.SkipAll)
                                return;
                        }
                    }

                }

            // Insert or replace
            DoInsert:
                string insertSql = @"
            INSERT OR REPLACE INTO GasConsumption
            (interval_start, interval_end, consumption)
            VALUES (@start, @end, @consumption);
            ";

                using (var cmd = new SQLiteCommand(insertSql, conn))
                {
                    cmd.Parameters.AddWithValue("@start", item.interval_start.ToString("o"));
                    cmd.Parameters.AddWithValue("@end", item.interval_end.ToString("o"));
                    cmd.Parameters.AddWithValue("@consumption", item.consumption);

                    cmd.ExecuteNonQuery();
                }
            }
        }

        public static void InsertSolarRow(SolarRow row, string dimension)
        {
            using (var conn = new SQLiteConnection("Data Source=" + DbPath))
            {
                conn.Open();

                string checkSql = @"
            SELECT COUNT(*) FROM SolarData
            WHERE date = @date AND period = @period AND dimension = @dimension
        ";

                using (var checkCmd = new SQLiteCommand(checkSql, conn))
                {
                    checkCmd.Parameters.AddWithValue("@date", row.Date.ToString("yyyy-MM-dd"));
                    checkCmd.Parameters.AddWithValue("@period", row.Period);
                    checkCmd.Parameters.AddWithValue("@dimension", dimension);

                    long count = (long)checkCmd.ExecuteScalar();

                    if (count > 0)
                    {
                        if (overwriteMode == OverwriteChoice.SkipAll)
                            return;

                        if (overwriteMode == OverwriteChoice.OverwriteAll)
                            goto DoInsert;

                        if (overwriteMode == OverwriteChoice.Ask)
                        {
                            using (var dlg = new FormOverwriteDialog(
                                       $"Solar data for {row.Date:yyyy-MM-dd} ({row.Period}) already exists.\nWhat would you like to do?"))
                            {
                                dlg.ShowDialog();
                                overwriteMode = dlg.Choice;

                                if (overwriteMode == OverwriteChoice.Skip ||
                                    overwriteMode == OverwriteChoice.SkipAll)
                                    return;

                                // Overwrite or OverwriteAll fall through
                            }
                        }
                    }

                }

                DoInsert:
                string insertSql = @"
            INSERT OR REPLACE INTO SolarData
            (date, period, feedin, gridConsumption, chargeEnergy, dischargeEnergy, loads, pvEnergy, dimension)
            VALUES (@date, @period, @feedin, @grid, @charge, @discharge, @loads, @pv, @dimension)
        ";

                using (var cmd = new SQLiteCommand(insertSql, conn))
                {
                    cmd.Parameters.AddWithValue("@date", row.Date.ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@period", row.Period);
                    cmd.Parameters.AddWithValue("@feedin", row.FeedIn);
                    cmd.Parameters.AddWithValue("@grid", row.GridConsumption);
                    cmd.Parameters.AddWithValue("@charge", row.ChargeEnergy);
                    cmd.Parameters.AddWithValue("@discharge", row.DischargeEnergy);
                    cmd.Parameters.AddWithValue("@loads", row.Loads);
                    cmd.Parameters.AddWithValue("@pv", row.PVEnergy);
                    cmd.Parameters.AddWithValue("@dimension", dimension);

                    cmd.ExecuteNonQuery();
                }
            }
        }

        public static void InsertMissingElectricity(
            ConsumptionItem item,
            bool isImport)
        {
            using (var conn = new SQLiteConnection(
                       "Data Source=" + DbPath))
            {
                conn.Open();

                string start = item.interval_start.ToString("o");
                string end = item.interval_end.ToString("o");

                // First ensure the interval exists.
                string insertSql = @"
            INSERT OR IGNORE INTO ElectricityConsumption
            (interval_start, interval_end, import, export)
            VALUES (@start, @end, NULL, NULL)";

                using (var cmd = new SQLiteCommand(insertSql, conn))
                {
                    cmd.Parameters.AddWithValue("@start", start);
                    cmd.Parameters.AddWithValue("@end", end);

                    cmd.ExecuteNonQuery();
                }

                // Only fill a missing value.
                string updateSql = isImport
                    ? @"UPDATE ElectricityConsumption
                SET import = @value
                WHERE interval_start = @start
                  AND import IS NULL"
                    : @"UPDATE ElectricityConsumption
                SET export = @value
                WHERE interval_start = @start
                  AND export IS NULL";

                using (var cmd = new SQLiteCommand(updateSql, conn))
                {
                    cmd.Parameters.AddWithValue(
                        "@value", item.consumption);

                    cmd.Parameters.AddWithValue("@start", start);

                    cmd.ExecuteNonQuery();
                }
            }
        }

        public static void InsertMissingGas(
            ConsumptionItem item)
        {
            using (var conn = new SQLiteConnection(
                       "Data Source=" + DbPath))
            {
                conn.Open();

                string sql = @"
            INSERT OR IGNORE INTO GasConsumption
            (interval_start, interval_end, consumption)
            VALUES (@start, @end, @consumption)";

                using (var cmd = new SQLiteCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue(
                        "@start", item.interval_start.ToString("o"));

                    cmd.Parameters.AddWithValue(
                        "@end", item.interval_end.ToString("o"));

                    cmd.Parameters.AddWithValue(
                        "@consumption", item.consumption);

                    cmd.ExecuteNonQuery();
                }

                string updateSql = @"
            UPDATE GasConsumption
            SET consumption = @consumption
            WHERE interval_start = @start
              AND consumption IS NULL";

                using (var cmd = new SQLiteCommand(updateSql, conn))
                {
                    cmd.Parameters.AddWithValue(
                        "@start", item.interval_start.ToString("o"));

                    cmd.Parameters.AddWithValue(
                        "@consumption", item.consumption);

                    cmd.ExecuteNonQuery();
                }
            }
        }
    }
}