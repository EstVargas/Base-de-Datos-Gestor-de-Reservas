using GestorReservas.Application.Abstractions;

namespace GestorReservas.Tests;

/// <summary>Reloj controlable para probar reglas de tiempo (48 horas, completar después del inicio).</summary>
public sealed class TestClock : IClock
{
    private TimeSpan _offset = TimeSpan.Zero;
    public DateTime UtcNow => DateTime.UtcNow + _offset;
    public void Advance(TimeSpan by) => _offset += by;
    public void Set(DateTime utc) => _offset = utc - DateTime.UtcNow;
    public void Reset() => _offset = TimeSpan.Zero;
}
