using System;

namespace EpisodeCompass.Server
{
    /// <summary>
    /// Settings start locked, lock again after a save, and cannot be unlocked or written while a scan runs.
    /// </summary>
    public sealed class SettingsLock
    {
        private readonly object sync = new object();
        private bool locked = true;

        public bool IsLocked(bool scanRunning)
        {
            lock (sync) return locked = locked || scanRunning;
        }

        public bool Set(bool value, bool scanRunning)
        {
            lock (sync) return locked = value || scanRunning;
        }

        /// <summary>A change that needs the settings unlocked but leaves them unlocked for further changes.</summary>
        public void Change(bool scanRunning, Action write)
        {
            lock (sync)
            {
                if (locked || scanRunning) throw new InvalidOperationException("Settings are locked. Unlock them first.");
                write();
            }
        }

        public void Save(bool scanRunning, Action write)
        {
            lock (sync)
            {
                if (locked || scanRunning) throw new InvalidOperationException("Settings are locked. Unlock them first.");
                write();
                locked = true;
            }
        }
    }
}
