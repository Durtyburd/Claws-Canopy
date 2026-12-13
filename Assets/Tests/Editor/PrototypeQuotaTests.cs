// Claw & Canopy: Economic invariants that prevent duplicate payouts and unintended quota loss.
// Setup: Include in a Unity Editor test assembly; excluded from ordinary runtime compilation.
#if UNITY_INCLUDE_TESTS
using ClawCanopy.Prototype;
using NUnit.Framework;

public sealed class PrototypeQuotaTests
{
    [Test]
    public void DeliveryAndPurchaseReceiptsPreventReplayWithoutReducingQuotaCredit()
    {
        var ledger = new QuotaLedger(100, 3, 0, 50);
        Assert.That(ledger.TryRecordDelivery("body-1", 100), Is.True);
        Assert.That(ledger.TryRecordDelivery("body-1", 100), Is.False);
        Assert.That(ledger.TryPurchase("purchase-1", 60), Is.True);
        Assert.That(ledger.TryPurchase("purchase-1", 60), Is.False);
        Assert.That(ledger.Cash, Is.EqualTo(40));
        Assert.That(ledger.QuotaCredit, Is.EqualTo(100));
    }

    [Test]
    public void QuotaSettlesOnlyOnFinalDayAndKeepsReceiptHistoryAcrossCycles()
    {
        var ledger = new QuotaLedger(100, 3, 0, 50);
        ledger.TryRecordDelivery("body-1", 100);
        Assert.That(ledger.AdvanceDay(), Is.EqualTo(QuotaSettlement.DayAdvanced));
        Assert.That(ledger.Day, Is.EqualTo(2));
        Assert.That(ledger.QuotaCredit, Is.EqualTo(100));
        ledger.AdvanceDay();
        Assert.That(ledger.AdvanceDay(), Is.EqualTo(QuotaSettlement.QuotaCompleted));
        Assert.That(ledger.Cycle, Is.EqualTo(2));
        Assert.That(ledger.Day, Is.EqualTo(1));
        Assert.That(ledger.QuotaTarget, Is.EqualTo(150));
        Assert.That(ledger.Cash, Is.EqualTo(100));
        Assert.That(ledger.QuotaCredit, Is.Zero);
        Assert.That(ledger.TryRecordDelivery("body-1", 100), Is.False);
    }

    [Test]
    public void FinalDayFailureIsTerminalAndNewLedgerRestoresStarterCash()
    {
        var ledger = new QuotaLedger(100, 1, 25, 50);
        Assert.That(ledger.AdvanceDay(), Is.EqualTo(QuotaSettlement.RunFailed));
        Assert.That(ledger.AdvanceDay(), Is.EqualTo(QuotaSettlement.AlreadyFailed));
        Assert.That(ledger.TryRecordDelivery("late", 100), Is.False);
        Assert.That(ledger.TryPurchase("late-purchase", 1), Is.False);
        var restarted = new QuotaLedger(100, 1, 25, 50);
        Assert.That(restarted.Cash, Is.EqualTo(25));
        Assert.That(restarted.RunFailed, Is.False);
    }

    [Test]
    public void InvalidOverflowingAndUnaffordableTransactionsDoNotConsumeReceipt()
    {
        var ledger = new QuotaLedger(100, 3, 10, 50);
        Assert.That(ledger.TryRecordDelivery("overflow", int.MaxValue), Is.False);
        Assert.That(ledger.TryRecordDelivery("overflow", 1), Is.True);
        Assert.That(ledger.TryRecordDelivery("", 10), Is.False);
        Assert.That(ledger.TryPurchase("later", 12), Is.False);
        ledger.TryRecordDelivery("body", 10);
        Assert.That(ledger.TryPurchase("later", 12), Is.True);
        Assert.That(ledger.Cash, Is.EqualTo(9));
        Assert.That(ledger.QuotaCredit, Is.EqualTo(11));
    }
}
#endif
