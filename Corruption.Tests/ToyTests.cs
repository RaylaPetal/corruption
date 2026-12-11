using Corruption.Core;

namespace Corruption.Tests;

/// One toy on its default settings behaves as every toy did before there were settings.
public class ToyControllerTests
{
    private static readonly DateTime T0 = EngineRig.T0;

    private static double? Update(ToyController toy, DateTime now, bool live, double arousal, double maximum, DateTime? climax)
    {
        var settings = new ToySettings();
        var input = new ToyInput(live, arousal, ContactState.None, climax, maximum);
        return toy.Update(now, ToyMapping.Target(now, input, settings), ToyMapping.Top(settings, maximum), ToyMapping.IsFast(now, input, settings));
    }

    [Fact]
    public void FollowsArousal()
    {
        var toy = new ToyController();
        Assert.Equal(0.6, Update(toy, T0, true, 60, 1, null)!.Value, 6);
        Assert.Equal(0.3, Update(toy, T0.AddSeconds(1), true, 60, 0.5, null)!.Value, 6);
    }

    [Fact]
    public void ClimaxBurstsForThreeSeconds()
    {
        var toy = new ToyController();
        Update(toy, T0, true, 50, 0.8, null);
        Assert.Equal(0.8, Update(toy, T0.AddSeconds(0.2), true, 20, 0.8, T0.AddSeconds(0.2))!.Value, 6);
        Assert.Null(Update(toy, T0.AddSeconds(2.9), true, 20, 0.8, T0.AddSeconds(0.2)));
        Assert.Equal(0.16, Update(toy, T0.AddSeconds(3.3), true, 20, 0.8, T0.AddSeconds(0.2))!.Value, 6);
    }

    [Fact]
    public void StopsWhenTheSceneEnds()
    {
        var toy = new ToyController();
        Update(toy, T0, true, 50, 1, null);
        Assert.Equal(0, Update(toy, T0.AddSeconds(0.1), false, 50, 1, null));
    }

    [Fact]
    public void SmallChangesAndFastChangesWait()
    {
        var toy = new ToyController();
        Update(toy, T0, true, 50, 1, null);
        Assert.Null(Update(toy, T0.AddSeconds(2), true, 51, 1, null));
        var toy2 = new ToyController();
        Update(toy2, T0, true, 50, 1, null);
        Assert.Null(Update(toy2, T0.AddSeconds(0.5), true, 60, 1, null));
        Assert.Equal(0.6, Update(toy2, T0.AddSeconds(1), true, 60, 1, null)!.Value, 6);
    }

    [Fact] public void NothingWhenUnchanged() => Assert.Null(Update(new ToyController(), T0, false, 0, 1, null));

    /// The whole controller as it was in 0.3.9.0, to compare against.
    private sealed class Before
    {
        private double sent;
        private DateTime lastSent = DateTime.MinValue;

        public double? Update(DateTime now, bool live, double arousal, double maximum, DateTime? climax)
        {
            var target = climax is { } at && now >= at && (now - at).TotalSeconds < 3 ? maximum : live ? Math.Clamp(arousal / 100, 0, 1) * maximum : 0;
            if (target == sent) return null;
            if (!(target == 0 || target >= maximum && target > sent))
            {
                if (Math.Abs(target - sent) < 0.02) return null;
                if ((now - lastSent).TotalSeconds < 1) return null;
            }
            sent = target;
            lastSent = now;
            return target;
        }
    }

    [Fact]
    public void DefaultsSendWhatTheyDidBefore()
    {
        var (old, toy) = (new Before(), new ToyController());
        DateTime? climax = null;
        var arousal = 0.0;
        var sends = 0;
        for (var frame = 0; frame < 60 * 60 * 15; frame++)
        {
            var now = T0.AddSeconds(frame / 60.0);
            if (frame % 600 == 599) arousal += 7;
            if (arousal >= 100) (arousal, climax) = (20, now);
            // A break in the middle.
            var live = frame is < 20000 or > 23000;
            var expected = old.Update(now, live, arousal, 0.7, climax);
            var actual = Update(toy, now, live, arousal, 0.7, climax);
            Assert.Equal(expected is null, actual is null);
            if (expected is null) continue;
            Assert.Equal(expected.Value, actual!.Value, 6);
            sends++;
        }
        Assert.True(sends > 50);
    }

    [Fact]
    public void MovementSendsAtMostTenTimesASecondButStopsAtOnce()
    {
        var toy = new ToyController();
        var sends = 0;
        for (var ms = 0; ms < 1000; ms += 5)
            if (toy.Update(T0.AddMilliseconds(ms), ms / 5 % 2 == 0 ? 1 : 0.3, 1, fast: true) is not null) sends++;
        Assert.InRange(sends, 5, 10);
        Assert.Equal(0, toy.Update(T0.AddMilliseconds(1001), 0, 1, fast: true));
    }
}

public class ToyMappingTests
{
    private static readonly DateTime T0 = EngineRig.T0;

    private static ContactState Contact(double depth, double speed = 0, bool entering = false)
        => new(new Contact(entering, "pussy", depth), 0, speed, true);

    private static double Target(ToySettings toy, ContactState contact, double arousal = 0, double maximum = 1)
        => ToyMapping.Target(T0, new ToyInput(true, arousal, contact, null, maximum), toy);

    private static ToySettings Moves(ToyDirection direction = ToyDirection.Either) => new() { Source = ToySource.Movement, Direction = direction };

    [Fact] public void HoldingDeepIsFortyPercent() => Assert.Equal(0.4, Target(Moves(), Contact(1)), 6);
    [Fact] public void MovingIsStronger() => Assert.Equal(0.2 + 0.5, Target(Moves(), Contact(0.5, speed: 0.75)), 6);
    [Fact] public void NeverMoreThanFull() => Assert.Equal(1, Target(Moves(), Contact(1, speed: 9)), 6);
    [Fact] public void NoContactIsNothing() => Assert.Equal(0, Target(Moves(), ContactState.None, arousal: 80));

    [Fact]
    public void Direction()
    {
        Assert.Equal(0, Target(Moves(ToyDirection.BeingEntered), Contact(1, entering: true)));
        Assert.True(Target(Moves(ToyDirection.BeingEntered), Contact(1)) > 0);
        Assert.Equal(0, Target(Moves(ToyDirection.Entering), Contact(1)));
        Assert.True(Target(Moves(ToyDirection.Entering), Contact(1, entering: true)) > 0);
    }

    [Fact]
    public void BothTakesTheStronger()
    {
        var both = new ToySettings { Source = ToySource.Both };
        Assert.Equal(0.8, Target(both, Contact(1), arousal: 80), 6);
        Assert.Equal(0.4, Target(both, Contact(1), arousal: 10), 6);
    }

    [Fact]
    public void WithoutBonesItFollowsArousal()
    {
        Assert.Equal(0.8, Target(Moves(), ContactState.Unreadable, arousal: 80), 6);
        Assert.True(ToyMapping.FallsBack(new ToyInput(true, 80, ContactState.Unreadable, null, 1), Moves()));
        Assert.False(ToyMapping.FallsBack(new ToyInput(true, 80, ContactState.None, null, 1), Moves()));
    }

    [Fact]
    public void RangeAndOverallMaximum()
    {
        var toy = new ToySettings { Min = 0.2f, Max = 0.6f };
        Assert.Equal(0.4, Target(toy, ContactState.None, arousal: 50), 5);
        Assert.Equal(0.2, Target(toy, ContactState.None, arousal: 50, maximum: 0.5), 5);
        Assert.Equal(0, Target(toy, ContactState.None, arousal: 0));
        // A minimum set above the maximum can't go over it.
        Assert.Equal(0.3, Target(new ToySettings { Min = 0.9f, Max = 0.3f }, ContactState.None, arousal: 50), 5);
    }

    [Theory]
    [InlineData(ToyCurve.Gentle, 0.25)]
    [InlineData(ToyCurve.Even, 0.5)]
    [InlineData(ToyCurve.Strong, 0.70710678)]
    public void Curves(ToyCurve curve, double expected) => Assert.Equal(expected, Target(new ToySettings { Curve = curve }, ContactState.None, arousal: 50), 6);

    [Fact]
    public void OffOrHeldIsNothingEvenAtAClimax()
    {
        var input = new ToyInput(true, 100, Contact(1), T0, 1);
        Assert.Equal(0, ToyMapping.Target(T0, input, new ToySettings { Enabled = false }));
        Assert.Equal(0, ToyMapping.Target(T0, input with { Held = true }, new ToySettings()));
    }

    [Theory]
    [InlineData(ToyClimax.Steady)]
    [InlineData(ToyClimax.Pulses)]
    public void AClimaxNeverGoesOverTheMaximum(ToyClimax style)
    {
        var toy = new ToySettings { Max = 0.5f };
        var strengths = Enumerable.Range(0, 300).Select(i => ToyMapping.Target(T0.AddMilliseconds(i * 10),
            new ToyInput(true, 20, ContactState.None, T0, 0.8, style), toy)).ToList();
        Assert.All(strengths, s => Assert.InRange(s, 0.05, 0.4 + 1e-9));
        Assert.Equal(0.4, strengths.Max(), 2);
        Assert.Equal(style == ToyClimax.Pulses, strengths.Min() < 0.2);
        Assert.Equal(0.8 * 0.5 * 0.2, ToyMapping.Target(T0.AddSeconds(3), new ToyInput(true, 20, ContactState.None, T0, 0.8, style), toy), 6);
    }

    [Fact] public void TwoOfTheSameToy() => Assert.Equal(["A", "B", "A 2"], ToyMapping.UniqueNames(["A", "B", "A"]));
}
