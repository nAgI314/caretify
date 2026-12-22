using Caretify.Overlay;
using Xunit;

namespace Caretify.Tests;

public sealed class MotionTests
{
    private static readonly MotionOptions Plain = new(Flip: false, Jump: false, AppearMs: null, DisappearMs: null);
    private static readonly MotionOptions All = new(Flip: true, Jump: true, AppearMs: 300, DisappearMs: 300);

    private static Rectangle Caret(int x, int y) => new(x, y, 2, 20);

    [Fact]
    public void NoCaret_IsHidden()
    {
        var motion = new CaretMotion();
        Assert.Equal(ScenePhase.None, motion.Update(0, null, All).Phase);
    }

    [Fact]
    public void Caret_ShowsMainAtItsPosition()
    {
        var motion = new CaretMotion();
        var scene = motion.Update(0, Caret(100, 100), Plain);
        Assert.Equal(ScenePhase.Main, scene.Phase);
        Assert.Equal(Caret(100, 100), scene.Caret);
        Assert.False(scene.Flipped);
    }

    [Fact]
    public void MovingLeftOnTheSameLine_FlipsAndRightRestores()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(100, 100), All);
        motion.Update(100, Caret(100, 100), All);
        Assert.True(motion.Update(200, Caret(80, 100), All).Flipped);
        Assert.True(motion.Update(300, Caret(80, 100), All).Flipped); // 止まっても向きは保つ
        Assert.False(motion.Update(400, Caret(90, 100), All).Flipped);
    }

    [Fact]
    public void FlipDisabled_NeverFlips()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(100, 100), Plain);
        Assert.False(motion.Update(100, Caret(50, 100), Plain).Flipped);
    }

    [Fact]
    public void NewLine_DoesNotFlip()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(300, 100), All);
        Assert.False(motion.Update(100, Caret(10, 120), All).Flipped);
    }

    [Fact]
    public void MovingDown_FallsFromTheOldPositionToTheNewOne()
    {
        var options = All with { AppearMs = null };
        var motion = new CaretMotion();
        motion.Update(0, Caret(10, 100), options);
        var start = motion.Update(1000, Caret(10, 140), options);
        Assert.Equal(100, start.Caret.Y);              // 動き始めは元の位置
        var middle = motion.Update(1175, Caret(10, 140), options);
        Assert.InRange(middle.Caret.Y, 101, 139);      // 途中
        Assert.True(middle.Caret.Y > start.Caret.Y);
        Assert.Equal(140, motion.Update(1400, Caret(10, 140), options).Caret.Y); // 着地
    }

    [Fact]
    public void MovingUp_JumpsHigherThanBothEnds()
    {
        var options = All with { AppearMs = null };
        var motion = new CaretMotion();
        motion.Update(0, Caret(10, 140), options);
        motion.Update(1000, Caret(10, 100), options);
        var top = motion.Update(1225, Caret(10, 100), options);
        Assert.True(top.Caret.Y < 100);                // 着地点より高く跳ぶ
        Assert.Equal(100, motion.Update(1500, Caret(10, 100), options).Caret.Y);
    }

    [Fact]
    public void JumpDisabled_FollowsCaretImmediately()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(10, 100), Plain);
        Assert.Equal(140, motion.Update(10, Caret(10, 140), Plain).Caret.Y);
    }

    [Fact]
    public void FarMove_IsNotAnimated()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(10, 100), All with { AppearMs = null });
        Assert.Equal(900, motion.Update(10, Caret(10, 900), All with { AppearMs = null }).Caret.Y);
    }

    [Fact]
    public void Appear_PlaysOnceThenMain()
    {
        var motion = new CaretMotion();
        Assert.Equal(ScenePhase.Appear, motion.Update(0, Caret(10, 10), All).Phase);
        Assert.Equal(ScenePhase.Appear, motion.Update(200, Caret(10, 10), All).Phase);
        Assert.Equal(ScenePhase.Main, motion.Update(300, Caret(10, 10), All).Phase);
    }

    [Fact]
    public void Disappear_PlaysAtTheLastPositionAfterAShortGrace()
    {
        var motion = new CaretMotion();
        var options = All with { AppearMs = null };
        motion.Update(0, Caret(50, 60), options);
        Assert.Equal(ScenePhase.Main, motion.Update(50, null, options).Phase);       // 一瞬の途切れは消さない
        var scene = motion.Update(200, null, options);
        Assert.Equal(ScenePhase.Disappear, scene.Phase);
        Assert.Equal(Caret(50, 60), scene.Caret);
        Assert.Equal(ScenePhase.Disappear, motion.Update(400, null, options).Phase);
        Assert.Equal(ScenePhase.None, motion.Update(600, null, options).Phase);
    }

    [Fact]
    public void Disappear_WithoutTheOption_HidesAtOnce()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(50, 60), Plain);
        Assert.Equal(ScenePhase.None, motion.Update(10, null, Plain).Phase);
    }

    [Fact]
    public void CaretReturningDuringDisappear_StartsOver()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(50, 60), All);
        motion.Update(400, Caret(50, 60), All);
        motion.Update(600, null, All);
        Assert.Equal(ScenePhase.Disappear, motion.Update(750, null, All).Phase);
        Assert.Equal(ScenePhase.Appear, motion.Update(800, Caret(200, 300), All).Phase);
    }

    [Fact]
    public void Clear_DropsRetainedSceneSoNoDisappearPlays()
    {
        var motion = new CaretMotion();
        motion.Update(0, Caret(50, 60), All);
        motion.Clear();
        Assert.Equal(ScenePhase.None, motion.Update(10, null, All).Phase);
        Assert.Equal(ScenePhase.None, motion.Update(500, null, All).Phase);
    }
}
