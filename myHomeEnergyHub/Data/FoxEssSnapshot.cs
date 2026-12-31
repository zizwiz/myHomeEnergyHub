using System;
using System.Collections.Generic;

namespace myHomeEnergyHub.Data
{
    public class FoxEssSnapshot
    {
        public HashSet<DateTime> Daily { get; } = new HashSet<DateTime>();

        public HashSet<DateTime> Monthly { get; } = new HashSet<DateTime>();

        public HashSet<int> Annual { get; } = new HashSet<int>();

        public Dictionary<int, HashSet<int>> AnnualMonths { get; } = new Dictionary<int, HashSet<int>>();
    }
}