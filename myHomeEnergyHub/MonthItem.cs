using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System;
using System.Globalization;

namespace myHomeEnergyHub
{
    public class MonthItem
    {
        public int Number { get; private set; }

        public MonthItem(int month)
        {
            Number = month;
        }

        public override string ToString()
        {
            return CultureInfo.CurrentCulture
                .DateTimeFormat.GetMonthName(Number);
        }
    }
}
