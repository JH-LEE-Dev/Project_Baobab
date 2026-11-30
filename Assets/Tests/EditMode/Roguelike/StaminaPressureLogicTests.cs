using NUnit.Framework;

/// <summary>
/// 스태미너 손실 판정 흐름을 검증한다(안전 / 손실 중 2상태, 손실 중 1초가 찰 때마다 1초 몫을 한 번에 깎는 초당 피해, 감소 합 상한).
/// 들어가는 순간에는 깎지 않아 1초 안에 T 미만으로 내리면 피해가 없다(버저비터).
/// </summary>
public class StaminaPressureLogicTests
{
    private StaminaPressureLogic logic;

    [SetUp]
    public void SetUp()
    {
        logic = new StaminaPressureLogic();
        logic.Configure(40, 2f);
    }

    [Test]
    public void BelowThreshold_StaysSafe_NoLoss_NoPulse()
    {
        float loss = logic.Tick(10f, 39, out bool bPulse);

        Assert.AreEqual(0f, loss);
        Assert.IsFalse(bPulse);
        Assert.AreEqual(EPressureState.Safe, logic.State);
    }

    [Test]
    public void AtThreshold_EntersLosing_NoImmediateLoss_NoPulse()
    {
        float loss = logic.Tick(0.5f, 40, out bool bPulse);

        Assert.AreEqual(EPressureState.Losing, logic.State);
        Assert.IsFalse(bPulse);
        Assert.AreEqual(0f, loss);
    }

    [Test]
    public void Losing_OneSecond_DealsOneSecondOfLossAtOnce_WithPulse()
    {
        logic.Tick(0.016f, 45, out bool _);

        float half = logic.Tick(0.5f, 45, out bool bHalf);
        Assert.AreEqual(0f, half);
        Assert.IsFalse(bHalf);

        float hit = logic.Tick(0.5f, 45, out bool bHit);
        Assert.IsTrue(bHit);
        Assert.AreEqual(2f, hit, 0.0001f);

        // 다음 1초가 차기 전에는 깎지 않는다.
        float none = logic.Tick(0.9f, 45, out bool bNone);
        Assert.AreEqual(0f, none);
        Assert.IsFalse(bNone);

        float second = logic.Tick(0.1f, 45, out bool bSecond);
        Assert.IsTrue(bSecond);
        Assert.AreEqual(2f, second, 0.0001f);
    }

    [Test]
    public void DroppingBelowThresholdWithinOneSecond_NoDamage_TimerRestarts()
    {
        logic.Tick(0.016f, 45, out bool _);
        logic.Tick(0.9f, 45, out bool _);

        // 1초가 차기 전에 T 미만: 피해 없이 안전으로.
        float stopped = logic.Tick(0.05f, 39, out bool bStopPulse);
        Assert.AreEqual(0f, stopped);
        Assert.IsFalse(bStopPulse);
        Assert.AreEqual(EPressureState.Safe, logic.State);

        // 다시 T 이상: 1초를 처음부터 센다.
        logic.Tick(0.016f, 45, out bool _);
        float early = logic.Tick(0.9f, 45, out bool bEarly);
        Assert.AreEqual(0f, early);
        Assert.IsFalse(bEarly);

        float hit = logic.Tick(0.1f, 45, out bool bHit);
        Assert.IsTrue(bHit);
        Assert.AreEqual(2f, hit, 0.0001f);
    }

    [Test]
    public void LargeDelta_DealsAllElapsedSeconds_PulsesOnlyOnce()
    {
        logic.Tick(0.016f, 50, out bool _);

        float loss = logic.Tick(3.5f, 50, out bool bPulse);
        Assert.IsTrue(bPulse);
        Assert.AreEqual(6f, loss, 0.0001f);

        // 남은 0.5초 + 0.4초는 아직 1초 미만이라 펄스가 몰려 나오지 않는다.
        float next = logic.Tick(0.4f, 50, out bool bNext);
        Assert.IsFalse(bNext);
        Assert.AreEqual(0f, next);

        float after = logic.Tick(0.1f, 50, out bool bAfter);
        Assert.IsTrue(bAfter);
        Assert.AreEqual(2f, after, 0.0001f);
    }

    [Test]
    public void Configure_NegativeLoss_ClampsToZero()
    {
        logic.Configure(40, -1f);

        Assert.AreEqual(0f, logic.LossPerSecond);
        logic.Tick(0.016f, 50, out bool _);
        Assert.AreEqual(0f, logic.Tick(1f, 50, out bool _));
    }

    [Test]
    public void ReducedLoss_SumIsCappedAtMaxReduce()
    {
        // 공통 패시브 MAX 35 + 인내의 시간 50 = 85 → 상한 70으로 잘려 손실 배율 0.3.
        Assert.AreEqual(0.6f * 0.3f, StaminaPressureLogic.ReducedLoss(0.6f, 35f + 50f, 70f), 0.0001f);
        // 상한 안쪽이면 그대로, 음수 감소는 0으로.
        Assert.AreEqual(2f * 0.91f, StaminaPressureLogic.ReducedLoss(2f, 9f, 70f), 0.0001f);
        Assert.AreEqual(2f, StaminaPressureLogic.ReducedLoss(2f, -10f, 70f), 0.0001f);
    }
}
