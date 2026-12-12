using Xunit;
using ServiceDesk.Domain;
namespace ServiceDesk.Tests;
public class TicketRulesTests
{
    [Theory]
    [InlineData(TicketStatus.Open,TicketStatus.InProgress,true)]
    [InlineData(TicketStatus.Open,TicketStatus.Closed,false)]
    [InlineData(TicketStatus.InProgress,TicketStatus.Resolved,true)]
    [InlineData(TicketStatus.InProgress,TicketStatus.Open,true)]
    [InlineData(TicketStatus.Resolved,TicketStatus.Closed,true)]
    [InlineData(TicketStatus.Resolved,TicketStatus.InProgress,true)]
    [InlineData(TicketStatus.Closed,TicketStatus.Open,true)]
    [InlineData(TicketStatus.Closed,TicketStatus.Resolved,false)]
    [InlineData(TicketStatus.Open,TicketStatus.Open,false)]
    public void Workflow(TicketStatus from,TicketStatus to,bool allowed) => Assert.Equal(allowed,TicketRules.CanTransition(from,to));
    [Theory]
    [InlineData(Priority.Low,72)] [InlineData(Priority.Medium,24)] [InlineData(Priority.High,8)] [InlineData(Priority.Critical,2)]
    public void Sla(Priority priority,int hours){var now=DateTime.UtcNow;Assert.Equal(now.AddHours(hours),TicketRules.Deadline(now,priority));}
    [Theory]
    [InlineData(TicketStatus.Open,true)] [InlineData(TicketStatus.InProgress,true)] [InlineData(TicketStatus.Resolved,false)] [InlineData(TicketStatus.Closed,false)]
    public void Overdue(TicketStatus status,bool expected){var now=DateTime.UtcNow;Assert.Equal(expected,TicketRules.IsOverdue(now.AddMinutes(-1),now,status));Assert.False(TicketRules.IsOverdue(now,now,status));}
}
