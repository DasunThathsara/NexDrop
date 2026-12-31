using System.Security.Cryptography;

namespace NexDrop;

public sealed class PairingPin
{
    readonly object gate = new();
    readonly Func<long> clock;
    readonly long lifetime;
    string pin = "";
    long expires, lockedUntil;
    int failures;
    public PairingPin(Func<long>? clock = null, long lifetimeMilliseconds = 600000)
    {
        this.clock = clock ?? (() => Environment.TickCount64); lifetime = lifetimeMilliseconds; Rotate();
    }
    void Rotate()
    {
        string next; do { next = RandomNumberGenerator.GetInt32(10000).ToString("D4"); } while (next == pin);
        pin = next; expires = clock() + lifetime;
    }
    void RenewExpired() { if (clock() >= expires) Rotate(); }
    public string Current { get { lock (gate) { RenewExpired(); return pin; } } }
    public int SecondsRemaining { get { lock (gate) { RenewExpired(); return (int)Math.Max(0, (expires - clock() + 999) / 1000); } } }
    public int LockedSeconds { get { lock (gate) return (int)Math.Max(0, (lockedUntil - clock() + 999) / 1000); } }
    public void Refresh() { lock (gate) { if (LockedSeconds > 0) throw new IOException("Pairing is paused. Try again in " + LockedSeconds + " seconds."); Rotate(); } }
    public string Begin()
    {
        lock (gate) { if (LockedSeconds > 0) throw new IOException("Too many incorrect PIN attempts. Try again in " + LockedSeconds + " seconds."); RenewExpired(); return pin; }
    }
    public void Confirm(string snapshot)
    {
        lock (gate) { if (snapshot != pin || clock() >= expires || LockedSeconds > 0) throw new IOException("The PIN changed or expired. Enter the receiver's current PIN."); failures = 0; }
    }
    public void Failed()
    {
        lock (gate) { if (++failures >= 3) { failures = 0; lockedUntil = clock() + 30000; Rotate(); } }
    }
}
