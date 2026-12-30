using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;

namespace myHomeEnergyHub.Data
{
    public static class DatabaseHistory
    {
        private static SQLiteConnection OpenConnection()
        {
            var conn = new SQLiteConnection(
                "Data Source=" + Database.DbPath);

            conn.Open();
            return conn;
        }

        // Returns the date associated with an Octopus reading.
        private static DateTime ParseReadingDate(string value)
        {
            DateTimeOffset timestamp;

            if (!DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out timestamp))
            {
                throw new FormatException(
                    "Invalid interval_start: " + value);
            }

            var uk = TimeZoneInfo.FindSystemTimeZoneById(
                "GMT Standard Time");

            return TimeZoneInfo.ConvertTime(timestamp, uk).DateTime;
        }

        public static List<int> GetYears(string source)
        {
            return GetAvailableDates(source)
                .Select(d => d.Date.Year)
                .Distinct()
                .OrderBy(y => y)
                .ToList();
        }

        public static List<int> GetMonths(string source, int year)
        {
            return GetAvailableDates(source)
                .Where(d => d.Date.Year == year)
                .Where(d => source != "Solar" ||
                            d.Dimension != "year")
                .Select(d => d.Date.Month)
                .Distinct()
                .OrderBy(m => m)
                .ToList();
        }

        public static List<int> GetDays(
            string source, int year, int month)
        {
            return GetAvailableDates(source)
                .Where(d => d.Date.Year == year)
                .Where(d => d.Date.Month == month)
                .Where(d => source != "Solar" ||
                            d.Dimension == "day")
                .Select(d => d.Date.Day)
                .Distinct()
                .OrderBy(d => d)
                .ToList();
        }

        private class AvailableDate
        {
            public DateTime Date { get; set; }
            public string Dimension { get; set; }
        }

        private static List<AvailableDate> GetAvailableDates(
            string source)
        {
            var dates = new List<AvailableDate>();

            string sql;

            switch (source)
            {
                case "Electricity":
                    sql = @"SELECT interval_start
                            FROM ElectricityConsumption";
                    break;

                case "Gas":
                    sql = @"SELECT interval_start
                            FROM GasConsumption";
                    break;

                case "Solar":
                    sql = @"SELECT date, dimension
                            FROM SolarData";
                    break;

                default:
                    throw new ArgumentException(
                        "Unknown energy source.");
            }

            using (var conn = OpenConnection())
            using (var cmd = new SQLiteCommand(sql, conn))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (source == "Solar")
                    {
                        string value = reader["date"].ToString();

                        DateTime date = DateTime.ParseExact(
                            value,
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture);

                        dates.Add(new AvailableDate
                        {
                            Date = date,
                            Dimension =
                                reader["dimension"].ToString()
                        });
                    }
                    else
                    {
                        dates.Add(new AvailableDate
                        {
                            Date = ParseReadingDate(
                                reader["interval_start"].ToString()),
                            Dimension = "day"
                        });
                    }
                }
            }

            return dates;
        }

        public static List<HistoryPoint> LoadOctopusData(string source, DateTime date, string dimension)
        {
            var readings = new List<HistoryPoint>();

            string sql;

            if (source == "Electricity")
            {
                sql = @"SELECT interval_start, import, export
                FROM ElectricityConsumption
                ORDER BY interval_start";
            }
            else if (source == "Gas")
            {
                sql = @"SELECT interval_start, consumption
                FROM GasConsumption
                ORDER BY interval_start";
            }
            else
            {
                throw new ArgumentException(
                    "Invalid Octopus energy source.");
            }

            using (var conn = OpenConnection())
            using (var cmd = new SQLiteCommand(sql, conn))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    DateTime readingDate = ParseReadingDate(
                        reader["interval_start"].ToString());

                    bool include;

                    if (dimension == "day")
                        include = readingDate.Date == date.Date;
                    else if (dimension == "month")
                        include = readingDate.Year == date.Year &&
                                  readingDate.Month == date.Month;
                    else
                        include = readingDate.Year == date.Year;

                    if (!include)
                        continue;

                    var point = new HistoryPoint
                    {
                        Date = readingDate
                    };

                    if (source == "Electricity")
                    {
                        point.Import = reader["import"] == DBNull.Value
                            ? (decimal?)null
                            : Convert.ToDecimal(reader["import"]);

                        point.Export = reader["export"] == DBNull.Value
                            ? (decimal?)null
                            : Convert.ToDecimal(reader["export"]);
                    }
                    else
                    {
                        point.Gas = reader["consumption"] == DBNull.Value
                            ? (decimal?)null
                            : Convert.ToDecimal(reader["consumption"]);
                    }

                    readings.Add(point);
                }
            }

            // Daily view: retain individual interval readings.
            if (dimension == "day")
                return readings.OrderBy(r => r.Date).ToList();

            // Monthly view: add readings together by day.
            // Yearly view: add readings together by month.
            return readings
                .GroupBy(r => dimension == "month"
                    ? r.Date.Date
                    : new DateTime(r.Date.Year, r.Date.Month, 1))
                .Select(g => new HistoryPoint
                {
                    Date = g.Key,

                    Import = g.Any(x => x.Import.HasValue)
                        ? g.Sum(x => x.Import ?? 0m)
                        : (decimal?)null,

                    Export = g.Any(x => x.Export.HasValue)
                        ? g.Sum(x => x.Export ?? 0m)
                        : (decimal?)null,

                    Gas = g.Any(x => x.Gas.HasValue)
                        ? g.Sum(x => x.Gas ?? 0m)
                        : (decimal?)null
                })
                .OrderBy(r => r.Date)
                .ToList();
        }

        public static List<HistoryPoint> LoadSolarData(DateTime date, string dimension)
        {
            var rows = new List<HistoryPoint>();

            string sql = @"
        SELECT date, period, feedin, gridConsumption,
               loads, pvEnergy
        FROM SolarData
        WHERE dimension = @dimension
        ORDER BY period";

            using (var conn = OpenConnection())
            using (var cmd = new SQLiteCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue(
                    "@dimension", dimension);

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DateTime storedDate = DateTime.ParseExact(
                            reader["date"].ToString(),
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture);

                        bool include;

                        if (dimension == "day")
                            include = storedDate.Date == date.Date;
                        else if (dimension == "month")
                            include = storedDate.Year == date.Year &&
                                      storedDate.Month == date.Month;
                        else
                            include = storedDate.Year == date.Year;

                        if (!include)
                            continue;

                        string period = reader["period"].ToString();

                        DateTime pointDate;

                        if (dimension == "day")
                        {
                            TimeSpan time;

                            if (!TimeSpan.TryParseExact(
                                    period,
                                    @"hh\:mm",
                                    CultureInfo.InvariantCulture,
                                    out time))
                            {
                                throw new FormatException(
                                    "Invalid solar hourly period: " + period);
                            }

                            pointDate = storedDate.Date.Add(time);
                        }
                        else if (dimension == "month")
                        {
                            string dayText = period.Replace("Day ", "");

                            int day;

                            if (!int.TryParse(dayText, out day))
                            {
                                throw new FormatException(
                                    "Invalid solar daily period: " + period);
                            }

                            if (day < 1 ||
                                day > DateTime.DaysInMonth(
                                    storedDate.Year, storedDate.Month))
                            {
                                throw new FormatException(
                                    "Solar day is outside the selected month: " +
                                    period);
                            }

                            pointDate = new DateTime(
                                storedDate.Year,
                                storedDate.Month,
                                day);
                        }
                        else if (dimension == "year")
                        {
                            int month = DateTime.ParseExact(
                                period,
                                "MMMM",
                                CultureInfo.CurrentCulture).Month;

                            pointDate = new DateTime(
                                storedDate.Year,
                                month,
                                1);
                        }
                        else
                        {
                            throw new ArgumentException(
                                "Unknown solar dimension: " + dimension);
                        }

                        rows.Add(new HistoryPoint
                        {
                            Date = pointDate,

                            Solar = Convert.ToDecimal(
                                reader["pvEnergy"]),

                            Loads = Convert.ToDecimal(
                                reader["loads"]),

                            GridImport = Convert.ToDecimal(
                                reader["gridConsumption"]),

                            FeedIn = Convert.ToDecimal(
                                reader["feedin"])
                        });
                    }
                }
            }

            return rows.OrderBy(r => r.Date).ToList();
        }

        public static List<int> GetAvailableYears(
            string source,
            string dimension)
        {
            return GetChartDates(source, dimension)
                .Select(d => d.Year)
                .Distinct()
                .OrderBy(y => y)
                .ToList();
        }

        public static List<int> GetAvailableMonths(
            string source,
            string dimension,
            int year)
        {
            return GetChartDates(source, dimension)
                .Where(d => d.Year == year)
                .Select(d => d.Month)
                .Distinct()
                .OrderBy(m => m)
                .ToList();
        }

        public static List<int> GetAvailableDays(
            string source,
            string dimension,
            int year,
            int month)
        {
            return GetChartDates(source, dimension)
                .Where(d => d.Year == year &&
                            d.Month == month)
                .Select(d => d.Day)
                .Distinct()
                .OrderBy(d => d)
                .ToList();
        }

        private static List<DateTime> GetChartDates(
            string source,
            string dimension)
        {
            var dates = new List<DateTime>();

            if (dimension != "day" &&
                dimension != "month" &&
                dimension != "year")
            {
                throw new ArgumentException(
                    "Invalid chart dimension.");
            }

            string sql;

            if (source == "Solar")
            {
                sql = @"
            SELECT DISTINCT date
            FROM SolarData
            WHERE dimension = @dimension";
            }
            else if (source == "Electricity")
            {
                sql = @"
            SELECT interval_start
            FROM ElectricityConsumption";
            }
            else if (source == "Gas")
            {
                sql = @"
            SELECT interval_start
            FROM GasConsumption";
            }
            else
            {
                throw new ArgumentException(
                    "Unknown energy source.");
            }

            using (var conn = OpenConnection())
            using (var cmd = new SQLiteCommand(sql, conn))
            {
                if (source == "Solar")
                {
                    cmd.Parameters.AddWithValue(
                        "@dimension", dimension);
                }

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (source == "Solar")
                        {
                            DateTime storedDate = DateTime.ParseExact(
                                reader["date"].ToString(),
                                "yyyy-MM-dd",
                                CultureInfo.InvariantCulture);

                            dates.Add(storedDate);
                        }
                        else
                        {
                            // Use the existing UK timezone conversion
                            // from DatabaseHistory.
                            DateTime readingDate = ParseReadingDate(
                                reader["interval_start"].ToString());

                            dates.Add(readingDate.Date);
                        }
                    }
                }
            }

            return dates;
        }

    }
}