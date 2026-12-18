using System;
using System.Collections.Generic;

namespace TradeOptimizer
{
    internal sealed class MarketReferenceCache
    {
        private readonly Dictionary<(string Market, string Item, PricingReferenceMode Mode, bool MerchantPerk), float> _values =
            new Dictionary<(string Market, string Item, PricingReferenceMode Mode, bool MerchantPerk), float>();
        private object? _campaign;
        private int _day;

        public float GetOrAdd(object campaign, int day,
            (string Market, string Item, PricingReferenceMode Mode, bool MerchantPerk) key, Func<float> calculate)
        {
            if (!ReferenceEquals(_campaign, campaign) || _day != day)
            {
                Clear();
                _campaign = campaign;
                _day = day;
            }

            if (_values.TryGetValue(key, out float reference)) return reference;
            reference = calculate();
            if (reference > 0f) _values.Add(key, reference);
            return reference;
        }

        public void Clear()
        {
            _values.Clear();
            _campaign = null;
        }
    }
}
