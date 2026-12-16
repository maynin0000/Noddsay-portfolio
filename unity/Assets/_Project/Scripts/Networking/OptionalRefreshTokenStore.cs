using System;
namespace Noddsay.Networking
{
    // The preference is supplied on Unity's main thread; token callbacks may run on a worker.
    public sealed class OptionalRefreshTokenStore : IRefreshTokenStore
    {
        private readonly IRefreshTokenStore disk;
        private readonly object sync = new object();
        private bool persist;
        private string memory;
        public OptionalRefreshTokenStore(IRefreshTokenStore disk, bool persist) { this.disk = disk; this.persist = persist; }
        public void SetPersistence(bool value)
        {
            lock (sync) { persist = value; if (!persist) disk.Clear(); else if (memory != null) disk.Save(memory); }
        }
        public string Load() { lock (sync) return persist ? disk.Load() : memory; }
        public void Save(string token) { lock (sync) { memory = token; if (persist) disk.Save(token); else disk.Clear(); } }
        public void Clear() { lock (sync) { memory = null; disk.Clear(); } }
    }
}
