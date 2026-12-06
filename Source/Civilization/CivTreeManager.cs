using System.Collections.Generic;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Runtime cache mapping live Culture instances to their CivTreeState.
    /// Cleared on world start/clear and individual Culture.Dispose.
    /// </summary>
    public sealed class CivTreeManager
    {
        private readonly Dictionary<Culture, CivTreeState> _states = new Dictionary<Culture, CivTreeState>();
        private readonly CivNodeLibrary _library;

        public CivTreeManager(CivNodeLibrary library)
        {
            _library = library;
        }

        public CivTreeState Get(Culture culture)
        {
            if (culture == null) return null;
            if (!_states.TryGetValue(culture, out var state))
            {
                state = new CivTreeState();
                state.LoadFrom(culture, CivNodeLibrary.RootNodeId);
                _states.Add(culture, state);
            }
            return state;
        }

        public void Remove(Culture culture)
        {
            if (culture != null) _states.Remove(culture);
        }

        public void Clear()
        {
            _states.Clear();
        }
    }
}
