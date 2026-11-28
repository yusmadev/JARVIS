using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

public class CalendarFeedTests
{
    [Fact]
    public void LitUnRendezVousAvecSaVirguleEchappee()
    {
        DateTimeOffset day = DateTimeOffset.Now.Date.AddDays(1).AddHours(9);
        string stamp = day.ToString("yyyyMMdd'T'HHmmss");
        string text = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nSUMMARY:Rendez-vous\\, dentiste\n" +
                      "DTSTART:" + stamp + "\nDTEND:" + stamp + "\nLOCATION:Cabinet\n" +
                      "END:VEVENT\nEND:VCALENDAR\n";

        IReadOnlyList<CalendarEvent> events = CalendarFeed.Parse(text,
            DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(5));

        CalendarEvent item = Assert.Single(events);
        Assert.Equal("Rendez-vous, dentiste", item.Title);
        Assert.Equal("Cabinet", item.Location);
        Assert.False(item.AllDay);
    }

    [Fact]
    public void LitUneJourneeEntiereEtIgnoreHorsFenetre()
    {
        DateTimeOffset tomorrow = DateTimeOffset.Now.Date.AddDays(1);
        string day = tomorrow.ToString("yyyyMMdd");
        string old = DateTimeOffset.Now.Date.AddDays(-40).ToString("yyyyMMdd");
        string text = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nSUMMARY:Sortie\nDTSTART:" + day +
                      "\nEND:VEVENT\nBEGIN:VEVENT\nSUMMARY:Vieux\nDTSTART:" + old +
                      "\nDTEND:" + old + "\nEND:VEVENT\nEND:VCALENDAR\n";

        IReadOnlyList<CalendarEvent> events = CalendarFeed.Parse(text,
            DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(5));

        CalendarEvent item = Assert.Single(events);
        Assert.Equal("Sortie", item.Title);
        Assert.True(item.AllDay);
    }
}
