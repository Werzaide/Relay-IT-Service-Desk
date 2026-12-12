using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using ServiceDesk.Domain;
namespace ServiceDesk.Web;
public static class ReportingEndpoints
{
    public static void MapReportingEndpoints(this WebApplication app){
        var staff=app.MapGroup("/api/reports").RequireAuthorization(p=>p.RequireRole("Admin","Agent"));
        staff.MapGet("/summary",async(DeskDb db,OperationsDb ops)=>{
            var now=DateTime.UtcNow;var q=db.Tickets.AsNoTracking();
            return Results.Ok(new{total=await q.CountAsync(),active=await q.CountAsync(t=>t.Status==TicketStatus.Open||t.Status==TicketStatus.InProgress),overdue=await q.CountAsync(t=>(t.Status==TicketStatus.Open||t.Status==TicketStatus.InProgress)&&t.DueUtc<now),assets=await ops.Assets.CountAsync(),priorities=await q.GroupBy(t=>t.Priority).Select(g=>new{priority=g.Key,count=g.Count()}).ToListAsync(),categories=await q.GroupBy(t=>t.Category).Select(g=>new{category=g.Key,count=g.Count()}).ToListAsync()});
        });
        staff.MapGet("/tickets/{format}",async(string format,DeskDb db)=>{
            if(format is not ("xlsx" or "pdf"))return Results.BadRequest(new{error="Supported formats: xlsx, pdf."});
            var count=await db.Tickets.CountAsync();
            if(count>10000)return Results.BadRequest(new{error="Export limit: 10,000 tickets."});
            var tickets=await db.Tickets.AsNoTracking().OrderBy(t=>t.Id).ToListAsync();
            var now=DateTime.UtcNow;
            var rows=tickets.Select(t=>new[]{t.Id.ToString(CultureInfo.InvariantCulture),t.Title,t.Category.ToString(),t.Priority.ToString(),t.Status.ToString(),t.CreatedUtc.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture),t.DueUtc.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture),TicketRules.IsOverdue(t.DueUtc,now,t.Status)?"Yes":"No"}).ToList();
            return format=="xlsx"?Results.File(ReportFiles.Workbook(rows),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","relay-tickets.xlsx"):Results.File(ReportFiles.Pdf(rows),"application/pdf","relay-tickets.pdf");
        });
    }
}
public static class ReportFiles
{
    private static readonly string[] Head=["ID","Subject","Category","Priority","Status","Created UTC","Due UTC","Overdue"];
    public static byte[] Workbook(List<string[]> rows){
        using var buffer=new MemoryStream();
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true)){
            void Add(string path,string content){using var writer=new StreamWriter(zip.CreateEntry(path).Open(),new UTF8Encoding(false));writer.Write(content);}
            Add("[Content_Types].xml","<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='xml' ContentType='application/xml'/><Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/><Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/></Types>");
            Add("_rels/.rels","<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument' Target='xl/workbook.xml'/></Relationships>");
            Add("xl/workbook.xml","<workbook xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'><sheets><sheet name='Tickets' sheetId='1' r:id='rId1'/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels","<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet' Target='worksheets/sheet1.xml'/></Relationships>");
            XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            string Clean(string s)=>new string(s.Where(c=>!char.IsControl(c)||c is '\n' or '\t' or '\r').ToArray());
            var all=new[]{Head}.Concat(rows);
            var columns=new XElement(ns+"cols",
                new XElement(ns+"col",new XAttribute("min",1),new XAttribute("max",1),new XAttribute("width",10),new XAttribute("customWidth",1)),
                new XElement(ns+"col",new XAttribute("min",2),new XAttribute("max",2),new XAttribute("width",52),new XAttribute("customWidth",1)),
                new XElement(ns+"col",new XAttribute("min",3),new XAttribute("max",8),new XAttribute("width",23),new XAttribute("customWidth",1)));
            var data=new XElement(ns+"sheetData");
            int rowNumber=0;
            foreach(var row in all){
                rowNumber++;
                var rowElement=new XElement(ns+"row",new XAttribute("r",rowNumber));
                for(int j=0;j<row.Length;j++){
                    var cell=new XElement(ns+"c",new XAttribute("r",((char)('A'+j)).ToString()+rowNumber),new XAttribute("t","inlineStr"),
                        new XElement(ns+"is",new XElement(ns+"t",Clean(row[j]))));
                    rowElement.Add(cell);
                }
                data.Add(rowElement);
            }
            var sheet=new XElement(ns+"worksheet",columns,data,new XElement(ns+"autoFilter",new XAttribute("ref",$"A1:H{rows.Count+1}")));
            Add("xl/worksheets/sheet1.xml",sheet.ToString(SaveOptions.DisableFormatting));
        }
        return buffer.ToArray();
    }
    public static byte[] Pdf(List<string[]> rows){
        // Simple portable PDF 1.4 with ASCII-safe text, fixed-width font and pagination.
        string Safe(string s)=>new string(s.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark).Select(c=>c is >= ' ' and <= '~'?c:'?').ToArray()).Replace("\\","\\\\").Replace("(","\\(").Replace(")","\\)");
        string Cut(string s,int n)=>s.Length>n?s[..(n-1)]+"~":s.PadRight(n);
        var lines=rows.Select(r=>Cut(r[0],7)+Cut(r[1],43)+Cut(r[3],11)+Cut(r[4],13)+Cut(r[6],19)+r[7]).ToList();
        var pages=lines.Chunk(42).ToList();if(pages.Count==0)pages.Add([]);
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>","","<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"};
        var ids=new List<int>();
        for(int i=0;i<pages.Count;i++){
            int page=objects.Count+1,stream=page+1;ids.Add(page);
            var content=new StringBuilder("BT /F1 15 Tf 38 555 Td ("+Safe("RELAY | Ticket report")+") Tj /F1 8 Tf 0 -18 Td ("+Safe($"Generated UTC {DateTime.UtcNow:yyyy-MM-dd HH:mm} | Page {i+1}/{pages.Count}")+") Tj 0 -20 Td ("+Safe("ID     Subject                                    Priority   Status       Due UTC            Overdue")+") Tj");
            foreach(var line in pages[i])content.Append(" 0 -11 Td (").Append(Safe(line)).Append(") Tj");
            content.Append(" ET");
            var body=content.ToString();
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Resources << /Font << /F1 3 0 R >> >> /Contents {stream} 0 R >>");
            objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(body)} >>\nstream\n{body}\nendstream");
        }
        objects[1]=$"<< /Type /Pages /Count {ids.Count} /Kids [{string.Join(" ",ids.Select(id=>$"{id} 0 R"))}] >>";
        using var output=new MemoryStream();void Write(string v)=>output.Write(Encoding.ASCII.GetBytes(v));
        Write("%PDF-1.4\n");var offsets=new List<long>();
        for(int i=0;i<objects.Count;i++){offsets.Add(output.Position);Write($"{i+1} 0 obj\n{objects[i]}\nendobj\n");}
        var xref=output.Position;Write($"xref\n0 {objects.Count+1}\n0000000000 65535 f \n");
        foreach(var off in offsets)Write($"{off:D10} 00000 n \n");
        Write($"trailer\n<< /Size {objects.Count+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");return output.ToArray();
    }
}
