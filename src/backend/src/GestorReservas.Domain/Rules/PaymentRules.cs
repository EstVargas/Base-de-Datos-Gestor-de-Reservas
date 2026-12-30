using System.Text.Json;
using GestorReservas.Domain.Common;
using static GestorReservas.Domain.Common.Codes.Reservation;

namespace GestorReservas.Domain.Rules;

/// <summary>Una regla de cancelación: cancelar con MinHoursBefore horas o más de anticipación cobra PenaltyPercent.</summary>
public sealed record CancellationRuleSnapshot(int MinHoursBefore, decimal PenaltyPercent);

/// <summary>Política de cancelación de un tour, tal como se copia en cada reserva al reservar.</summary>
public sealed record CancellationPolicy(decimal NoShowPenaltyPercent, IReadOnlyList<CancellationRuleSnapshot> Rules)
{
    public static readonly CancellationPolicy None = new(100, []);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Las reservas anteriores al bloque 8 no tienen copia: no-show cobra 100 % y cancelar no cobra.</summary>
    public static CancellationPolicy FromJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? None : JsonSerializer.Deserialize<CancellationPolicy>(json, Json) ?? None;

    /// <summary>Se usa la regla con el mayor MinHoursBefore que se cumpla. Si ninguna se cumple, no hay cargo.</summary>
    public decimal PenaltyFor(double hoursBefore) =>
        Rules.Where(r => hoursBefore >= r.MinHoursBefore).OrderByDescending(r => r.MinHoursBefore)
            .Select(r => r.PenaltyPercent).FirstOrDefault();
}

/// <summary>Cómo queda el dinero de una reserva terminada entre la operadora y la reservante.</summary>
/// <param name="Charged">Lo que el cliente paga en total (el total del tour, o el cargo por cancelación o no-show).</param>
/// <param name="Commission">Comisión de la reservante sobre lo cobrado.</param>
/// <param name="CollectedByReservant">Lo que la reservante le cobró al cliente.</param>
/// <param name="CollectedByOperator">Lo que la operadora le cobró al cliente.</param>
/// <param name="OperatorOwes">Lo que la operadora le debe a la reservante (comisión no cobrada por la reservante).</param>
/// <param name="ReservantOwes">Lo que la reservante le debe a la operadora (lo cobrado a crédito menos su comisión).</param>
public sealed record ReservationBalance(
    decimal Charged, decimal Commission, decimal CollectedByReservant, decimal CollectedByOperator,
    decimal OperatorOwes, decimal ReservantOwes)
{
    /// <summary>Positivo: la reservante le debe a la operadora. Negativo: la operadora le debe a la reservante.</summary>
    public decimal Net => ReservantOwes - OperatorOwes;
}

/// <summary>
/// Reglas de pago entre aliados (decisión 2026-12-10).
/// FULL_AT_TOUR: el cliente paga todo a la operadora el día del tour; la operadora le debe la comisión a la reservante.
/// COMMISSION_PREPAID: la reservante cobró su comisión al cliente al reservar; la operadora cobra solo el balance. Nadie le debe al otro.
/// CREDIT: el cliente paga todo a la reservante; la reservante le paga a la operadora el total menos la comisión.
/// Si el cliente cancela o no llega, el cargo sale de la política de cancelación del tour. La comisión es proporcional
/// al cargo por defecto, y un administrador la puede cambiar o quitar (decisión 2026-12-10).
/// </summary>
public static class PaymentRules
{
    /// <summary>Estados que ya no cambian y por eso cuentan en las cuentas entre aliados.</summary>
    public static readonly IReadOnlyCollection<string> Settleable = [Completed, NoShow, Cancelled];

    /// <summary>Lo que la operadora cobra el día del tour, según la modalidad.</summary>
    public static decimal DueAtTour(string paymentMode, decimal total, decimal commission) => paymentMode switch
    {
        Codes.PaymentMode.CommissionPrepaid => total - commission,
        Codes.PaymentMode.Credit => 0m,
        _ => total,
    };

    /// <summary>Lo que falta cobrar si el cliente ya le pagó una parte a la operadora en su web (bloque 12).</summary>
    public static decimal AfterPaidOnline(decimal due, decimal? paidOnline) => Math.Max(0, due - (paidOnline ?? 0));

    /// <summary>Lo que se debe a crédito mientras la reserva sigue abierta (total menos comisión).</summary>
    public static decimal CreditExposure(decimal total, decimal commission) => Math.Max(0, total - commission);

    /// <summary>Monto que paga el cliente según el estado final. Null si la reserva todavía no termina.</summary>
    public static decimal? DefaultCharge(string status, decimal total, decimal? penaltyPercent) => status switch
    {
        Completed => total,
        NoShow or Cancelled => Round(total * (penaltyPercent ?? (status == NoShow ? 100 : 0)) / 100m),
        Rejected => 0m,
        _ => null,
    };

    /// <param name="commissionOverride">Comisión fijada a mano (por ejemplo, 0 en una cancelación). Null = proporcional a lo cobrado.</param>
    public static ReservationBalance Balance(string paymentMode, decimal total, decimal fullCommission, decimal charged, decimal? commissionOverride = null)
    {
        // El cargo nunca pasa del total (la API lo valida), así que la comisión proporcional nunca pasa de la original.
        var commission = commissionOverride ?? (total <= 0 ? 0 : Round(fullCommission * charged / total));
        return paymentMode switch
        {
            Codes.PaymentMode.CommissionPrepaid => new(charged, commission, commission, charged - commission, 0, 0),
            Codes.PaymentMode.Credit => new(charged, commission, charged, 0, 0, charged - commission),
            _ => new(charged, commission, 0, charged, commission, 0),
        };
    }

    /// <summary>Pasa un saldo a la moneda de liquidación con el tipo de cambio copiado en la reserva.</summary>
    public static ReservationBalance Convert(ReservationBalance b, decimal rate) => rate == 1m ? b : new(
        Round(b.Charged * rate), Round(b.Commission * rate), Round(b.CollectedByReservant * rate),
        Round(b.CollectedByOperator * rate), Round(b.OperatorOwes * rate), Round(b.ReservantOwes * rate));

    /// <summary>Decimales con que la base guarda el tipo de cambio (DECIMAL(18,6)).</summary>
    public const int ExchangeRateDecimals = 6;

    /// <summary>
    /// Tipo de cambio para reservar en tourCurrency dentro de la alianza: unidades de la moneda de la alianza por 1
    /// unidad de tourCurrency. Null si la alianza no acepta esa moneda (FIXED solo acepta la suya).
    /// </summary>
    public static decimal? RateFor(string currencyMode, string allianceCurrency, string? secondaryCurrency, decimal? exchangeRate, string tourCurrency) =>
        tourCurrency == allianceCurrency ? 1m
        : currencyMode == Codes.CurrencyMode.ExchangeRate && tourCurrency == secondaryCurrency && exchangeRate > 0 ? exchangeRate
        : null;

    /// <summary>Período de liquidación que contiene la fecha (semana lunes-domingo, quincena 1-15 y 16-fin, o mes).</summary>
    public static (DateOnly From, DateOnly To) PeriodContaining(string period, DateOnly date) => period switch
    {
        Codes.SettlementPeriod.Weekly => WeekOf(date),
        Codes.SettlementPeriod.Biweekly => date.Day <= 15
            ? (new DateOnly(date.Year, date.Month, 1), new DateOnly(date.Year, date.Month, 15))
            : (new DateOnly(date.Year, date.Month, 16), new DateOnly(date.Year, date.Month, 1).AddMonths(1).AddDays(-1)),
        _ => (new DateOnly(date.Year, date.Month, 1), new DateOnly(date.Year, date.Month, 1).AddMonths(1).AddDays(-1)),
    };

    private static (DateOnly, DateOnly) WeekOf(DateOnly date)
    {
        var monday = date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
        return (monday, monday.AddDays(6));
    }

    private static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}
