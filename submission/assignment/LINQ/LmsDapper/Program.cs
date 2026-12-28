using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;

using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));
var connectionString = settings.RootElement.GetProperty("ConnectionStrings").GetProperty("LmsDev").GetString();
using var connection = new SqlConnection(connectionString);
await connection.OpenAsync();

// D01
Console.WriteLine("D01 | Page | Course Code | Course Title | Credit Hours | Department");
await PrintCourses(1, "CS", "data", 3);
await PrintCourses(2);

async Task PrintCourses(int page, string? department = null, string? title = null, decimal? minHours = null)
{
    const int pageSize = 10;
    var parameters = new DynamicParameters();
    parameters.Add("Department", department);
    parameters.Add("Title", title);
    parameters.Add("MinHours", minHours);
    parameters.Add("Offset", (page - 1) * pageSize);
    parameters.Add("PageSize", pageSize);

    var courses = await connection.QueryAsync<CourseRow>("""
        SELECT c.Code, c.Title, c.CreditHours, d.Name AS DepartmentName
        FROM academic.Courses c
        JOIN academic.Departments d ON d.Id = c.DepartmentId
        WHERE (@Department IS NULL OR d.Code = @Department)
          AND (@Title IS NULL OR CHARINDEX(@Title, c.Title) > 0)
          AND (@MinHours IS NULL OR c.CreditHours >= @MinHours)
        ORDER BY c.Title, c.Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """, parameters);

    foreach (var c in courses)
        Console.WriteLine($"{page} | {c.Code} | {c.Title} | {c.CreditHours} | {c.DepartmentName}");
}

record CourseRow(string Code, string Title, decimal CreditHours, string DepartmentName);
