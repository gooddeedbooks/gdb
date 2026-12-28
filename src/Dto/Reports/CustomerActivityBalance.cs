using System;
using System.Collections.Generic;

namespace Dto.Reports
{
    public static class CustomerActivityBalance
    {
        public static decimal? Calculate(IEnumerable<ActivityEntry> entries, int? customerId = null, DateTime? through = null)
        {
            decimal balance = 0;
            foreach (var entry in entries)
            {
                if ((customerId.HasValue && entry.EntityId != customerId.Value) ||
                    (through.HasValue && entry.Date.Date > through.Value.Date))
                    continue;
                if (!entry.Debit.HasValue || !entry.Credit.HasValue)
                    return null;

                balance += entry.Debit.Value - entry.Credit.Value;
            }
            return balance;
        }
    }
}
