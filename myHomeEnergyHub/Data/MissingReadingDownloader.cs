using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace myHomeEnergyHub.Data
{
    public static class MissingReadingDownloader
    {
        public static async Task<int> DownloadAsync(
            OctopusClient client,
            MissingReadingFinder.ReadingType type,
            List<MissingPeriod> periods,
            string meterPoint,
            string serial)
        {
            int totalSaved = 0;

            string meterType =
                type == MissingReadingFinder.ReadingType.Gas
                    ? "gas"
                    : "electricity";

            foreach (var period in periods)
            {
                string url = BuildUrl(
                    meterType,
                    meterPoint,
                    serial,
                    period.FromUtc,
                    period.ToUtc);

                var response =
                    await client.GetConsumptionAsync(url);

                if (response.results == null ||
                    response.results.Length == 0)
                {
                    continue;
                }

                // Ensure we only save half-hour intervals
                // that were requested for this missing block.
                var validReadings = response.results
                    .Where(r =>
                    {
                        DateTime start = ToUtc(r.interval_start);
                        DateTime end = ToUtc(r.interval_end);

                        return start >= period.FromUtc &&
                               start < period.ToUtc &&
                               end - start ==
                                   TimeSpan.FromMinutes(30) &&
                               start.Ticks %
                                   TimeSpan.FromMinutes(30).Ticks == 0;
                    })
                    .ToList();

                int saved = MissingReadingStorage.SaveReadings(
                    type, validReadings);

                totalSaved += saved;
            }

            return totalSaved;
        }

        private static DateTime ToUtc(DateTime date)
        {
            if (date.Kind == DateTimeKind.Utc)
                return date;

            if (date.Kind == DateTimeKind.Local)
                return date.ToUniversalTime();

            throw new ArgumentException(
                "Octopus returned a timestamp without timezone.");
        }

        private static string BuildUrl(
            string meterType,
            string meterPoint,
            string serial,
            DateTime fromUtc,
            DateTime toUtc)
        {
            string endpoint;

            if (meterType == "electricity")
                endpoint = "electricity-meter-points/";
            else if (meterType == "gas")
                endpoint = "gas-meter-points/";
            else
                throw new ArgumentException("Invalid meter type.");

            DateTime inclusiveEnd = toUtc.AddSeconds(-1);

            return
                "https://api.octopus.energy/v1/" +
                endpoint +
                Uri.EscapeDataString(meterPoint) +
                "/meters/" +
                Uri.EscapeDataString(serial) +
                "/consumption/" +
                "?period_from=" +
                Uri.EscapeDataString(
                    fromUtc.ToString("yyyy-MM-ddTHH:mm:ssZ")) +
                "&period_to=" +
                Uri.EscapeDataString(
                    inclusiveEnd.ToString("yyyy-MM-ddTHH:mm:ssZ")) +
                "&page_size=1000&order_by=period";
        }
    }
}