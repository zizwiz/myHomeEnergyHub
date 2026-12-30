using System;

namespace myHomeEnergyHub.Data
{
    public class CompletenessReportRow
    {
        public DateTime Date { get; set; }

        public int Expected { get; set; }

        public int ImportMissing { get; set; }

        public int ExportMissing { get; set; }

        public int GasMissing { get; set; }

        public string Status { get; set; }

        public string SolarDaily { get; set; }

        public string SolarMonthly { get; set; }

        public string SolarAnnual { get; set; }

        public int TotalMissing
        {
            get
            {
                return ImportMissing +
                       ExportMissing +
                       GasMissing;
            }
        }
    }
}