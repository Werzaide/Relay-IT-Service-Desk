using ServiceDesk.Domain;
namespace ServiceDesk.Web;
public static class SlaCalendar
{
    public static DateTime Deadline(DateTime createdUtc,Priority priority,IConfiguration config){
        if(!config.GetValue<bool>("Sla:BusinessHours"))return TicketRules.Deadline(createdUtc,priority);
        var start=Math.Clamp(config.GetValue("Sla:StartHour",9),0,23);
        var end=Math.Clamp(config.GetValue("Sla:EndHour",17),start+1,24);
        return BusinessDeadline(createdUtc,(TicketRules.Deadline(createdUtc,priority)-createdUtc).TotalHours,start,end);
    }
    public static DateTime BusinessDeadline(DateTime now,double hours,int start,int end){
        if(start<0||end>24||start>=end||hours<0)throw new ArgumentOutOfRangeException();
        while(hours>0){
            if(now.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday){now=now.Date.AddDays(1).AddHours(start);continue;}
            var opening=now.Date.AddHours(start); var closing=now.Date.AddHours(end);
            if(now<opening)now=opening;
            if(now>=closing){now=now.Date.AddDays(1).AddHours(start);continue;}
            var available=(closing-now).TotalHours;
            if(hours<=available)return now.AddHours(hours);
            hours-=available;now=now.Date.AddDays(1).AddHours(start);
        }
        return now;
    }
}
