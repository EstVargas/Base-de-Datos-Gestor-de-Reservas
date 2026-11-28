using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using static GestorReservas.Domain.Common.Codes.Reservation;

namespace GestorReservas.Tests;

public sealed class DomainRuleTests
{
    [Theory]
    [InlineData(Requested, Confirmed, true)]
    [InlineData(Requested, Rejected, true)]
    [InlineData(Requested, Cancelled, true)]
    [InlineData(Requested, Completed, false)]
    [InlineData(Confirmed, Cancelled, true)]
    [InlineData(Confirmed, Completed, true)]
    [InlineData(Confirmed, NoShow, true)]
    [InlineData(Confirmed, Rejected, false)]
    [InlineData(Rejected, Confirmed, false)]
    [InlineData(Cancelled, Confirmed, false)]
    [InlineData(Completed, Cancelled, false)]
    [InlineData(NoShow, Completed, false)]
    public void Status_transitions_follow_the_spec_matrix(string from, string to, bool allowed) =>
        Assert.Equal(allowed, ReservationStatusMachine.CanTransition(from, to));

    [Fact]
    public void Cancelled_and_rejected_free_their_seats()
    {
        Assert.DoesNotContain(Cancelled, ReservationStatusMachine.HoldingSeats);
        Assert.DoesNotContain(Rejected, ReservationStatusMachine.HoldingSeats);
        Assert.Equal(4, ReservationStatusMachine.HoldingSeats.Count);
    }

    [Fact]
    public void A_schedule_runs_only_on_its_days_and_never_on_an_exception()
    {
        var calendar = new OperationCalendar { Monday = true, Wednesday = true };
        var monday = new DateOnly(2026, 11, 30);
        Assert.True(OperationRules.IsOperatingOn(calendar, [], monday));
        Assert.False(OperationRules.IsOperatingOn(calendar, [], monday.AddDays(1)));
        Assert.False(OperationRules.IsOperatingOn(calendar, [monday], monday));
        Assert.False(OperationRules.IsOperatingOn(null, [], monday));
    }

    [Theory]
    [InlineData("PERCENTAGE", 10, 50, 3, 15)]
    [InlineData("PERCENTAGE", 12.5, 33.33, 1, 4.17)]
    [InlineData("FIXED", 5, 50, 3, 15)]
    public void Commission_is_calculated_per_spec(string type, decimal value, decimal price, int people, decimal expected) =>
        Assert.Equal(expected, OperationRules.Commission(type, value, price, people));

    [Fact]
    public void Changes_are_allowed_only_more_than_48_hours_before_the_start()
    {
        var start = new DateTime(2026, 12, 10, 15, 0, 0, DateTimeKind.Utc);
        Assert.True(OperationRules.CanModify(start, start.AddHours(-49)));
        Assert.False(OperationRules.CanModify(start, start.AddHours(-48)));
        Assert.False(OperationRules.CanModify(start, start.AddHours(-1)));
    }

    [Fact]
    public void Start_time_uses_the_operator_time_zone()
    {
        // Costa Rica es UTC-6 todo el año.
        var utc = OperationRules.StartUtc(new DateOnly(2026, 12, 10), new TimeOnly(9, 0), "America/Costa_Rica");
        Assert.Equal(new DateTime(2026, 12, 10, 15, 0, 0), utc);
    }
}
