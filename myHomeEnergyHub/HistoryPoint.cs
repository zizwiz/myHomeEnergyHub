using System;

namespace myHomeEnergyHub
{
    public class HistoryPoint
    {
        public DateTime Date { get; set; }

        public decimal? Import { get; set; }
        public decimal? Export { get; set; }
        public decimal? Gas { get; set; }

        public decimal? Solar { get; set; }
        public decimal? Loads { get; set; }
        public decimal? GridImport { get; set; }
        public decimal? FeedIn { get; set; }
    }
}