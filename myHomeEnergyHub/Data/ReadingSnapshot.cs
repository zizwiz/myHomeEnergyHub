using System;
using System.Collections.Generic;

namespace myHomeEnergyHub.Data
{
    public class ReadingSnapshot
    {
        public HashSet<DateTime> Import { get; } =
            new HashSet<DateTime>();

        public HashSet<DateTime> Export { get; } =
            new HashSet<DateTime>();

        public HashSet<DateTime> Gas { get; } =
            new HashSet<DateTime>();
    }
}