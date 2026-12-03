using BuddyBee.Api.Tools;
using System.Globalization;
namespace BuddyBee.Tests;

public class TimeToolTests
{
    [Fact]
    public async Task ExecuteAsync_NoTimezone_ReturnsUtcTime()
    {
        // Arrange
        var tool = new TimeTool();
        var arguments = new Dictionary<string, object>();

        // Act
        var result = await tool.ExecuteAsync(arguments);

        // Assert
        Assert.True(result.Success);
        Assert.EndsWith("(UTC)", result.Output);
        Assert.Equal("", result.Error);
    }

    [Fact]
    public async Task ExecuteAsync_KolkataTimezone_ConvertsTimeAndShowsZoneName()
    {
        // Arrange
        var tool = new TimeTool();
        var arguments = new Dictionary<string, object>
        {
            ["timezone"] = "Asia/Kolkata"
        };

        // Act
        var result = await tool.ExecuteAsync(arguments);

        // Assert
        Assert.True(result.Success);
        Assert.EndsWith("(Asia/Kolkata)", result.Output);

        var timeText = result.Output.Substring(0, 19);
        var returnedTime = DateTime.ParseExact(timeText, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var expectedTime = DateTime.UtcNow.AddHours(5.5);
        var difference = (returnedTime - expectedTime).Duration();

        Assert.True(difference < TimeSpan.FromMinutes(1));
    }

    
    [Fact]
    public async Task ExecuteAsync_UnknownTimezone_ReturnsFailureWithHelpfulMessage()
    {
        // Arrange
        var tool = new TimeTool();
        var arguments = new Dictionary<string, object>
        {
            ["timezone"] = "Not/AZone"
        };

        // Act
        var result = await tool.ExecuteAsync(arguments);

        // Assert
        Assert.False(result.Success);
        Assert.Equal("", result.Output);
        Assert.Contains("Unknown timezone: Not/AZone", result.Error);
    }
}