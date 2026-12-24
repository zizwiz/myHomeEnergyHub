namespace myHomeEnergyHub.Data
{
    public class RecoverySummaryRow
    {
        public string EnergyType { get; set; }

        public int MissingBefore { get; set; }

        public int Recovered { get; set; }

        public int StillMissing { get; set; }
    }
}