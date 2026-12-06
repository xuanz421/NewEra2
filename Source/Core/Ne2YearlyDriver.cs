using System;
using System.Collections.Generic;

namespace NewEra2.Core
{
    /// <summary>
    /// Shared yearly tick driver for all 2.0 systems.
    /// Marks the first observed world year without firing catch-up ticks on load.
    /// </summary>
    public sealed class Ne2YearlyDriver
    {
        private readonly List<Action<int>> _listeners = new List<Action<int>>();
        private int _lastObservedYear = int.MinValue;

        public void Register(Action<int> yearlyHandler)
        {
            if (yearlyHandler != null && !_listeners.Contains(yearlyHandler))
                _listeners.Add(yearlyHandler);
        }

        public void Reset()
        {
            _lastObservedYear = int.MinValue;
        }

        public void Update()
        {
            var map = World.world;
            if (map == null || map.cultures == null || SmoothLoader.isLoading()) return;

            int currentYear = Date.getCurrentYear();
            if (_lastObservedYear == int.MinValue)
            {
                _lastObservedYear = currentYear;
                return;
            }
            if (currentYear <= _lastObservedYear) return;

            _lastObservedYear = currentYear;
            for (int i = 0; i < _listeners.Count; i++)
            {
                _listeners[i](currentYear);
            }
        }
    }
}
