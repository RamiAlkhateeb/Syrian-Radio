using NinarFmPlayer.Shared;

namespace NinarFmPlayer.Tests;

public class InstallOfferTests
{
    private static readonly DateOnly First = new(2026, 12, 30);

    [Fact]
    public void Waits_until_someone_listened_or_came_back()
    {
        var offer = new InstallOffer(First);
        Assert.False(offer.IsDue(First, hasListened: false));
        Assert.True(offer.IsDue(First, hasListened: true));
        Assert.True(offer.IsDue(First.AddDays(1), hasListened: false));
    }

    [Fact]
    public void Comes_back_once_a_week_later()
    {
        var once = new InstallOffer(First).Refuse(First);
        Assert.False(once.IsDue(First.AddDays(6), hasListened: true));
        Assert.True(once.IsDue(First.AddDays(7), hasListened: true));
        Assert.False(once.Refuse(First.AddDays(7)).IsDue(First.AddDays(365), hasListened: true));
    }

    [Fact]
    public void Survives_saving()
    {
        var offer = new InstallOffer(First);
        Assert.Equal(offer, InstallOffer.Read(offer.Write()));
        Assert.Equal(offer.Refuse(First), InstallOffer.Read(offer.Refuse(First).Write()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("x|y|z")]
    [InlineData("2026-12-30")]
    public void Unreadable_is_nothing(string? text) => Assert.Null(InstallOffer.Read(text));

    [Fact]
    public void Names_the_day() =>
        Assert.Equal(("الأربعاء", "30 كانون الأول"), (ArabicDate.Weekday(First), ArabicDate.DayAndMonth(First)));
}
