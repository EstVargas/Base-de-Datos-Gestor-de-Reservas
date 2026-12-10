using GestorReservas.Domain.Rules;
using static GestorReservas.Domain.Common.Codes.PaymentMode;
using static GestorReservas.Domain.Common.Codes.Reservation;

namespace GestorReservas.Tests;

/// <summary>Reglas de pago entre aliados (decisión 2026-12-10), sin base de datos.</summary>
public sealed class PaymentRuleTests
{
    [Fact]
    public void Full_payment_at_the_tour_means_the_operator_owes_the_commission()
    {
        var b = PaymentRules.Balance(FullAtTour, total: 200, fullCommission: 20, charged: 200);
        Assert.Equal((200m, 20m, 0m, 200m, 20m, 0m), (b.Charged, b.Commission, b.CollectedByReservant, b.CollectedByOperator, b.OperatorOwes, b.ReservantOwes));
        Assert.Equal(-20, b.Net);
        Assert.Equal(200, PaymentRules.DueAtTour(FullAtTour, 200, 20));
    }

    [Fact]
    public void Prepaid_commission_leaves_nothing_owed_and_the_operator_collects_only_the_balance()
    {
        var b = PaymentRules.Balance(CommissionPrepaid, 200, 20, 200);
        Assert.Equal((20m, 180m, 0m), (b.CollectedByReservant, b.CollectedByOperator, b.Net));
        Assert.Equal(180, PaymentRules.DueAtTour(CommissionPrepaid, 200, 20));
    }

    [Fact]
    public void Credit_means_the_reservant_pays_the_total_minus_its_commission()
    {
        var b = PaymentRules.Balance(Credit, 200, 20, 200);
        Assert.Equal((200m, 0m, 180m, 180m), (b.CollectedByReservant, b.CollectedByOperator, b.ReservantOwes, b.Net));
        Assert.Equal(0, PaymentRules.DueAtTour(Credit, 200, 20));
    }

    [Fact]
    public void A_cancellation_charge_carries_a_proportional_commission()
    {
        var b = PaymentRules.Balance(Credit, total: 200, fullCommission: 20, charged: 100);
        Assert.Equal(10, b.Commission);
        Assert.Equal(90, b.ReservantOwes);
    }

    [Fact]
    public void An_administrator_can_set_or_remove_the_commission()
    {
        var b = PaymentRules.Balance(Credit, total: 200, fullCommission: 20, charged: 100, commissionOverride: 0);
        Assert.Equal((0m, 100m), (b.Commission, b.ReservantOwes));
        var f = PaymentRules.Balance(FullAtTour, 200, 20, 100, commissionOverride: 15);
        Assert.Equal(15, f.OperatorOwes);
    }

    [Fact]
    public void The_cancellation_rule_with_the_most_hours_that_still_applies_wins()
    {
        var policy = new CancellationPolicy(100, [new(48, 0), new(24, 50), new(0, 100)]);
        Assert.Equal(0, policy.PenaltyFor(72));
        Assert.Equal(0, policy.PenaltyFor(48));
        Assert.Equal(50, policy.PenaltyFor(30));
        Assert.Equal(100, policy.PenaltyFor(2));
        Assert.Equal(0, CancellationPolicy.None.PenaltyFor(1));
        Assert.Equal(3, CancellationPolicy.FromJson(policy.ToJson()).Rules.Count);
    }

    [Theory]
    [InlineData(Completed, null, 200)]
    [InlineData(NoShow, null, 200)]
    [InlineData(NoShow, 50, 100)]
    [InlineData(Cancelled, null, 0)]
    [InlineData(Cancelled, 25, 50)]
    [InlineData(Rejected, null, 0)]
    public void The_default_charge_depends_on_the_final_status(string status, int? penalty, int expected) =>
        Assert.Equal(expected, PaymentRules.DefaultCharge(status, 200, penalty));

    [Fact]
    public void Open_reservations_have_no_charge_yet()
    {
        Assert.Null(PaymentRules.DefaultCharge(Requested, 200, null));
        Assert.Null(PaymentRules.DefaultCharge(Confirmed, 200, null));
    }

    [Fact]
    public void Settlement_periods_are_weeks_from_monday_fortnights_or_months()
    {
        var thursday = new DateOnly(2026, 12, 10);
        Assert.Equal((new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13)), PaymentRules.PeriodContaining("WEEKLY", thursday));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 15)), PaymentRules.PeriodContaining("BIWEEKLY", thursday));
        Assert.Equal((new DateOnly(2026, 2, 16), new DateOnly(2026, 2, 28)), PaymentRules.PeriodContaining("BIWEEKLY", new DateOnly(2026, 2, 20)));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), PaymentRules.PeriodContaining("MONTHLY", thursday));
    }
}
