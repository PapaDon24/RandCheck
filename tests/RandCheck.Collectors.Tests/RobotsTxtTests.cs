namespace RandCheck.Collectors.Tests;

public class RobotsTxtTests
{
    private static Uri U(string path) => new($"https://www.example.co.za{path}");

    [Fact]
    public void Follows_makro_style_wildcard_rules()
    {
        var robots = RobotsTxt.Parse(
            "User-agent: *\nAllow: /\nDisallow: */account/login*\nDisallow: */offer-list*\nDisallow: /account/\n",
            "RandCheckBot");

        Assert.True(robots.IsAllowed(U("/oreo-biscuit/p/itm22512b5a1acaa?pid=CKBH")));
        Assert.True(robots.IsAllowed(U("/grocery/pr?sid=73z&page=2")));
        Assert.False(robots.IsAllowed(U("/foo/account/login?x=1")));
        Assert.False(robots.IsAllowed(U("/oreo/offer-list?pid=1")));
        Assert.False(robots.IsAllowed(U("/account/orders")));
    }

    [Fact]
    public void Reads_crawl_delay_and_blocks_search()
    {
        var robots = RobotsTxt.Parse("User-agent: * \nDisallow: */search/ \nCrawl-delay: 10 \n", "RandCheckBot");

        Assert.Equal(TimeSpan.FromSeconds(10), robots.CrawlDelay);
        Assert.False(robots.IsAllowed(U("/c/search/milk")));
        Assert.True(robots.IsAllowed(U("/p/clover-milk-2l")));
    }

    [Fact]
    public void A_group_for_our_bot_wins_over_the_star_group()
    {
        var robots = RobotsTxt.Parse(
            "User-agent: *\nAllow: /\n\nUser-agent: RandCheckBot\nDisallow: /\n",
            "RandCheckBot");

        Assert.False(robots.IsAllowed(U("/anything")));
    }

    [Fact]
    public void Longest_rule_wins_and_allow_wins_a_tie()
    {
        var robots = RobotsTxt.Parse("User-agent: *\nDisallow: /shop\nAllow: /shop/specials\nAllow: /x\nDisallow: /x\n", "RandCheckBot");

        Assert.True(robots.IsAllowed(U("/shop/specials/today")));
        Assert.False(robots.IsAllowed(U("/shop/cart")));
        Assert.True(robots.IsAllowed(U("/x")));
    }

    [Fact]
    public void Dollar_anchors_the_end()
    {
        var robots = RobotsTxt.Parse("User-agent: *\nDisallow: /*.pdf$\n", "RandCheckBot");

        Assert.False(robots.IsAllowed(U("/files/menu.pdf")));
        Assert.True(robots.IsAllowed(U("/files/menu.pdf?v=2")));
    }

    [Theory]
    [InlineData(3, 59, false)]
    [InlineData(4, 0, true)]
    [InlineData(8, 44, true)]
    [InlineData(8, 45, false)]
    [InlineData(20, 0, false)]
    public void Visit_time_limits_the_hours_bots_may_fetch(int hour, int minute, bool allowed)
    {
        var robots = RobotsTxt.Parse("User-agent: *\nDisallow: */cart\nCrawl-delay: 10\nVisit-time: 0400-0845 # UTC\n", "RandCheckBot");

        Assert.Equal(allowed, robots.IsVisitTime(new DateTimeOffset(2026, 12, 23, hour, minute, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Without_visit_time_any_hour_is_fine() =>
        Assert.True(RobotsTxt.Parse("User-agent: *\nAllow: /\n", "RandCheckBot").IsVisitTime(DateTimeOffset.UnixEpoch));
}
