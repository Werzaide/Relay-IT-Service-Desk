namespace ServiceDesk.Domain;

public enum Priority { Low, Medium, High, Critical }
public enum TicketStatus { Open, InProgress, Resolved, Closed }
public enum Category { Hardware, Software, Network, Access, Other }

public static class TicketRules
{
    public static bool CanTransition(TicketStatus from, TicketStatus to) => (from, to) switch
    {
        (TicketStatus.Open, TicketStatus.InProgress) => true,
        (TicketStatus.InProgress, TicketStatus.Open or TicketStatus.Resolved) => true,
        (TicketStatus.Resolved, TicketStatus.InProgress or TicketStatus.Closed) => true,
        (TicketStatus.Closed, TicketStatus.Open) => true,
        _ => false
    };
    public static DateTime Deadline(DateTime createdUtc, Priority priority) => createdUtc.AddHours(priority switch
    {
        Priority.Low => 72, Priority.Medium => 24, Priority.High => 8, Priority.Critical => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(priority))
    });
    public static bool IsOverdue(DateTime deadline, DateTime now, TicketStatus status) =>
        status is TicketStatus.Open or TicketStatus.InProgress && now > deadline;
}
