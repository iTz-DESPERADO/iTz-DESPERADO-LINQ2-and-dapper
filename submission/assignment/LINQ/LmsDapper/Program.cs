using ClosedXML.Excel;
using static RepoDb.SqlConnectionExtension;
using static RepoDb.SqlServerGlobalConfiguration;
using Field = RepoDb.Field;
using System.Data;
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

// D02

Console.WriteLine("\nD02 | Login");

var existingEmail = await connection.QueryFirstAsync<string>("""
    SELECT Email FROM [identity].Users WHERE Status = @Active AND IsDeleted = @Deleted ORDER BY Id
    """, new { Active = 1, Deleted = false });

foreach (var email in new[] { existingEmail, "ghost@simulation.academy" })
{
    var user = await connection.QuerySingleOrDefaultAsync<LoginUser>("""
        SELECT Id, FirstName, Status FROM [identity].Users WHERE Email = @Email
        """, new { Email = email });

    Console.WriteLine(user is null ? "wrong e-mail or password" : $"welcome {user.FirstName}");
}

// D03

Console.WriteLine("\nD03 | Course creation");

const string code = "CS999";

var existingId = await connection.QueryFirstOrDefaultAsync<int?>(
    "SELECT Id FROM academic.Courses WHERE Code = @Code", new { Code = code });
int courseId;
if (existingId.HasValue)
{
    courseId = existingId.Value;

    Console.WriteLine($"{code} already exists (Id {courseId})");
}
else
{
    courseId = await connection.ExecuteScalarAsync<int>("""
        INSERT INTO academic.Courses (DepartmentId, Code, Title, CreditHours)
        OUTPUT INSERTED.Id
        VALUES ((SELECT Id FROM academic.Departments WHERE Code = @Department), @Code, @Title, @Hours)
        """, new { Department = "CS", Code = code, Title = "Cloud Security", Hours = 3 });

    Console.WriteLine($"created {code}, Id {courseId}");
}

// D04

var term = await connection.QueryFirstAsync<AcademicTerm>("""
    SELECT TOP (1) Id, TermCode, Name FROM delivery.AcademicTerms
    WHERE Status = @Current ORDER BY StartDate DESC, Id DESC
    """, new { Current = 1 });

Console.WriteLine($"\nD04 | Term Code | Term Name\n{term.TermCode} | {term.Name}");

// D05

int[] unpaidStatuses = [2, 3, 6];

var dashboard = await connection.QuerySingleAsync<Dashboard>("""
    SELECT
        (SELECT COUNT(*) FROM [identity].StudentProfiles sp
         JOIN [identity].Users u ON u.Id = sp.UserId
         WHERE u.Status = @Active AND u.IsDeleted = @Deleted) AS ActiveStudents,
        (SELECT COUNT(*) FROM delivery.Sections
         WHERE TermId = @TermId AND Status = @Open) AS OpenSections,
        (SELECT COUNT(*) FROM finance.Invoices
         WHERE Status IN @UnpaidStatuses AND TotalAmount > PaidAmount) AS UnpaidInvoices
    """, new { Active = 1, Deleted = false, TermId = term.Id, Open = 1, UnpaidStatuses = unpaidStatuses });

Console.WriteLine("\nD05 | Active Students | Open Sections | Unpaid Invoices");

Console.WriteLine($"{dashboard.ActiveStudents} | {dashboard.OpenSections} | {dashboard.UnpaidInvoices}");

// D06

var now = DateTime.UtcNow;

const string currency = "EGP";

var overdue = await connection.ExecuteScalarAsync<decimal>("""
    SELECT COALESCE(SUM(TotalAmount - PaidAmount), 0)
    FROM finance.Invoices
    WHERE Status IN @UnpaidStatuses AND TotalAmount > PaidAmount
      AND DueAtUtc < @Now AND CurrencyCode = @Currency
    """, new { UnpaidStatuses = unpaidStatuses, Now = now, Currency = currency });

Console.WriteLine($"\nD06 | Overdue Amount (EGP)\n{overdue:N2}");

// D07

Console.WriteLine("\nD07 | Section | Published At | Title");

const int published = 2;

var examples = await connection.QueryAsync<SectionExample>("""
    SELECT * FROM (
        SELECT TOP (1) s.Id, s.SectionCode FROM delivery.Sections s
        WHERE EXISTS (SELECT 1 FROM communication.Announcements a
                      WHERE a.SectionId = s.Id AND a.Status = @Published AND a.PublishedAtUtc <= @Now)
        ORDER BY s.Id
    ) AS WithNews
    UNION ALL
    SELECT * FROM (
        SELECT TOP (1) s.Id, s.SectionCode FROM delivery.Sections s
        WHERE NOT EXISTS (SELECT 1 FROM communication.Announcements a WHERE a.SectionId = s.Id)
        ORDER BY s.Id
    ) AS WithoutNews
    """, new { Published = published, Now = now });

foreach (var section in examples)
{
    var announcement = await connection.QueryFirstOrDefaultAsync<Announcement>("""
        SELECT TOP (1) PublishedAtUtc, Title FROM communication.Announcements
        WHERE SectionId = @SectionId AND Status = @Published AND PublishedAtUtc <= @Now
        ORDER BY PublishedAtUtc DESC, Id DESC
        """, new { SectionId = section.Id, Published = published, Now = now });

    Console.WriteLine(announcement is null
        ? $"{section.SectionCode} (Id {section.Id}) | No announcements yet"
        : $"{section.SectionCode} (Id {section.Id}) | {announcement.PublishedAtUtc:u} | {announcement.Title}");
}

// D08

Console.WriteLine("\nD08 | Term | Enrolled | Completed | Failed | Average Score");

var stats = await connection.QueryAsync<TermStats>("""
    SELECT t.TermCode, COUNT(*) AS Enrolled,
           SUM(CASE WHEN es.Code = @Completed THEN 1 ELSE 0 END) AS Completed,
           SUM(CASE WHEN es.Code = @Failed THEN 1 ELSE 0 END) AS Failed,
           AVG(e.FinalScore) AS AverageScore
    FROM delivery.Enrollments e
    JOIN ref.EnrollmentStatuses es ON es.Id = e.EnrollmentStatusId
    JOIN delivery.Sections s ON s.Id = e.SectionId
    JOIN academic.Courses c ON c.Id = s.CourseId
    JOIN delivery.AcademicTerms t ON t.Id = s.TermId
    WHERE c.Code = @Code
    GROUP BY t.Id, t.TermCode, t.StartDate
    HAVING COUNT(*) >= @Minimum
    ORDER BY t.StartDate, t.Id
    """, new { Code = "CS101", Completed = "COMPLETED", Failed = "FAILED", Minimum = 20 });

foreach (var row in stats)
    Console.WriteLine($"{row.TermCode} | {row.Enrolled} | {row.Completed} | {row.Failed} | {row.AverageScore?.ToString("F2") ?? "N/A"}");

// D09

Console.WriteLine("\nD09 | Section → Course Title");

var sections = await connection.QueryAsync<Section, Course, Section>("""
    SELECT s.Id, s.SectionCode, c.Id, c.Code, c.Title
    FROM delivery.Sections s
    JOIN academic.Courses c ON c.Id = s.CourseId
    WHERE s.TermId = @TermId
    ORDER BY s.SectionCode, s.Id
    """, (section, course) =>
    {
        section.Course = course;

        return section;
    }, new { TermId = term.Id }, splitOn: "Id");

foreach (var section in sections)
    Console.WriteLine($"{section.SectionCode} → {section.Course.Title}");

// D10

var modules = new List<string> { "Introduction", "Threat Models", "Cloud IAM", "Final Project" }
    .Select((title, index) => new { CourseId = courseId, Title = title, SortOrder = index + 1 })
    .ToList();

// Dapper executes the command once per list item
var added = await connection.ExecuteAsync("""
    INSERT INTO content.CourseModules (CourseId, Title, SortOrder)
    SELECT @CourseId, @Title, @SortOrder
    WHERE NOT EXISTS (SELECT 1 FROM content.CourseModules
                      WHERE CourseId = @CourseId AND SortOrder = @SortOrder)
    """, modules);

Console.WriteLine($"\nD10 | {added} modules added");

// D11

string[] codes = [code, "OLD101", "OLD102"];

var retired = await connection.ExecuteAsync("""
    UPDATE academic.Courses SET IsActive = @Retired
    WHERE Code IN @Codes AND IsActive = @Active
    """, new { Codes = codes, Retired = false, Active = true });

Console.WriteLine($"\nD11 | {retired} {(retired == 1 ? "course" : "courses")} retired");

// D12

Console.WriteLine("\nD12 | Cashier");

var invoiceId = await connection.QueryFirstOrDefaultAsync<long?>("""
    SELECT TOP (1) Id FROM finance.Invoices
    WHERE Status IN @UnpaidStatuses AND TotalAmount > PaidAmount
      AND CurrencyCode = @Currency AND IssuedAtUtc IS NOT NULL
    ORDER BY IssuedAtUtc, Id
    """, new { UnpaidStatuses = unpaidStatuses, Currency = currency });

if (invoiceId is null)
{
    Console.WriteLine("No unpaid invoices");
}
else
{
    var cashierId = await connection.QueryFirstAsync<long>("""
        SELECT TOP (1) u.Id FROM [identity].Users u
        JOIN [identity].UserRoles ur ON ur.UserId = u.Id
        JOIN [identity].Roles r ON r.Id = ur.RoleId
        WHERE r.Code = @Role AND u.Status = @Active AND u.IsDeleted = @Deleted AND ur.IsDeleted = @Deleted
        ORDER BY u.Id
        """, new { Role = "FINANCE_OFFICER", Active = 1, Deleted = false });

    var remaining = await Pay(invoiceId.Value, 500m, cashierId);

    if (remaining.HasValue)
        await Pay(invoiceId.Value, remaining.Value + 1m, cashierId);
}

async Task<decimal?> Pay(long id, decimal amount, long cashierId)
{
    using var transaction = connection.BeginTransaction();

    var paymentId = await connection.ExecuteScalarAsync<long>("""
        INSERT INTO finance.Payments
            (InvoiceId, PaymentMethodId, Amount, CurrencyCode, PaidAtUtc, CreatedByUserId, Kind, Status)
        OUTPUT INSERTED.Id
        VALUES (@Id, (SELECT Id FROM ref.PaymentMethods WHERE Code = @Method),
                @Amount, @Currency, @PaidAt, @CashierId, @Kind, @Succeeded)
        """, new
    {
        Id = id, Method = "CASH", Amount = amount, Currency = currency,
        PaidAt = DateTime.UtcNow, CashierId = cashierId, Kind = 1, Succeeded = 2
    }, transaction);

    var updated = await connection.ExecuteAsync("""
        UPDATE finance.Invoices
        SET PaidAmount = PaidAmount + @Amount,
            Status = CASE WHEN PaidAmount + @Amount = TotalAmount THEN @Paid
                          WHEN Status = @Overdue THEN @Overdue ELSE @Partial END
        WHERE Id = @Id AND Status IN @UnpaidStatuses AND CurrencyCode = @Currency
          AND TotalAmount - PaidAmount >= @Amount
        """, new
    {
        Id = id, Amount = amount, UnpaidStatuses = unpaidStatuses, Currency = currency,
        Paid = 4, Overdue = 6, Partial = 3
    }, transaction);

    if (updated != 1)
    {
        transaction.Rollback();

        Console.WriteLine("rolled back: payment is more than the remaining amount");

        return null;
    }

    var balance = await connection.ExecuteScalarAsync<decimal>(
        "SELECT TotalAmount - PaidAmount FROM finance.Invoices WHERE Id = @Id",
        new { Id = id }, transaction);

    transaction.Commit();

    Console.WriteLine($"payment {paymentId} recorded, remaining {balance:F2} EGP");

    return balance;
}

// B01

Console.WriteLine("\nB01 | Gateway login events");

var userIds = (await connection.QueryAsync<long>("SELECT Id FROM [identity].Users ORDER BY Id")).ToList();

if (userIds.Count == 0)
    throw new InvalidOperationException("No users available for the login events.");

const int eventCount = 50_000;
const int batchSize = 5_000;
const string actionCode = "LOGIN";

var startUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

using var logs = new DataTable();

logs.Columns.Add("OccurredAtUtc", typeof(DateTime)).DateTimeMode = DataSetDateTime.Utc;
logs.Columns.Add("ActorUserId", typeof(long));
logs.Columns.Add("ActionCode", typeof(string));
logs.Columns.Add("EntitySchema", typeof(string));
logs.Columns.Add("EntityName", typeof(string));
logs.Columns.Add("EntityKey", typeof(string));

for (int i = 0; i < eventCount; i++)
{
    var userId = userIds[i % userIds.Count];

    logs.Rows.Add(startUtc.AddMinutes(i), userId, actionCode, "identity", "Users", userId.ToString());
}

const string countLogins = "SELECT COUNT(*) FROM operations.AuditLogs WHERE ActionCode = @ActionCode";

using (var transaction = connection.BeginTransaction())
{
    var parameters = new { ActionCode = actionCode };

    var before = await connection.ExecuteScalarAsync<int>(countLogins, parameters, transaction);

    using var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction)
    {
        DestinationTableName = "operations.AuditLogs",
        BatchSize = batchSize
    };

    foreach (DataColumn column in logs.Columns)
        bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);

    await bulkCopy.WriteToServerAsync(logs);

    var after = await connection.ExecuteScalarAsync<int>(countLogins, parameters, transaction);

    if (after - before != eventCount)
        throw new InvalidOperationException("Unexpected number of LOGIN rows.");

    transaction.Commit();

    Console.WriteLine($"before LOGIN rows: {before:N0}");

    Console.WriteLine($"copy {logs.Rows.Count:N0} rows copied in {eventCount / batchSize} batches");

    Console.WriteLine($"after LOGIN rows: {after:N0}");
}

// B02

Console.WriteLine("\nB02 | Student updates");

RepoDb.GlobalConfiguration.Setup().UseSqlServer();

var students = await connection.QueryAsync<(string StudentNumber, decimal? CurrentGpa)>(
    "SELECT StudentNumber, CurrentGpa FROM [identity].StudentProfiles");

var studentNumbers = students.Select(s => s.StudentNumber).ToHashSet(StringComparer.OrdinalIgnoreCase);

var currentGpas = students.ToDictionary(s => s.StudentNumber, s => s.CurrentGpa, StringComparer.OrdinalIgnoreCase);

var updates = new Dictionary<string, (decimal? Gpa, string? Phone)>(StringComparer.OrdinalIgnoreCase);

int rows = 0, unknown = 0, invalid = 0, duplicates = 0;

using (var workbook = new XLWorkbook(Path.Combine(AppContext.BaseDirectory, "student-updates.xlsx")))
{
    var sheet = workbook.Worksheet("Students");

    foreach (var row in sheet.RowsUsed().Skip(1))
    {
        rows++;

        var number = row.Cell(1).GetString().Trim();

        if (!studentNumbers.Contains(number))
        {
            unknown++;

            Console.WriteLine($"Row {row.RowNumber()}: unknown student number");

            continue;
        }

        var gpaCell = row.Cell(2);

        decimal? gpa = currentGpas[number];

        if (!gpaCell.IsEmpty())
        {
            if (!gpaCell.TryGetValue<decimal>(out var value) || value < 0 || value > 4)
            {
                invalid++;

                Console.WriteLine($"Row {row.RowNumber()}: invalid GPA");

                continue;
            }

            gpa = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        var phone = row.Cell(3).GetString().Trim();

        if (updates.ContainsKey(number))
            duplicates++;

        updates[number] = (gpa, phone.Length == 0 ? null : phone);
    }
}

using var studentTable = new DataTable();

studentTable.Columns.Add("StudentNumber", typeof(string));
studentTable.Columns.Add("CurrentGpa", typeof(decimal));
studentTable.Columns.Add("EmergencyContactPhone", typeof(string));

foreach (var (number, update) in updates)
    studentTable.Rows.Add(number, update.Gpa, update.Phone);

Console.WriteLine($"Rows in file: {rows:N0}");

Console.WriteLine($"Rejected: {unknown + invalid} ({unknown} unknown student number, {invalid} invalid GPA)");

Console.WriteLine($"Duplicates removed: {duplicates:N0}");

Console.WriteLine($"Sent to database: {studentTable.Rows.Count:N0}");

using (var transaction = connection.BeginTransaction())
{
    var updated = await connection.BulkUpdateAsync(
        "[identity].[StudentProfiles]",
        studentTable,
        qualifiers: Field.From("StudentNumber"),
        transaction: transaction);

    if (updated != studentTable.Rows.Count)
        throw new InvalidOperationException("Unexpected number of updated students.");

    transaction.Commit();

    Console.WriteLine($"Updated in database: {updated:N0}");
}

record CourseRow(string Code, string Title, decimal CreditHours, string DepartmentName);
record LoginUser(long Id, string FirstName, byte Status);
record AcademicTerm(int Id, string TermCode, string Name);
record Dashboard(int ActiveStudents, int OpenSections, int UnpaidInvoices);
record SectionExample(long Id, string SectionCode);
record Announcement(DateTime PublishedAtUtc, string Title);
record TermStats(string TermCode, int Enrolled, int Completed, int Failed, decimal? AverageScore);
record Course(int Id, string Code, string Title);

class Section
{
    public long Id { get; set; }
    public string SectionCode { get; set; } = "";
    public Course Course { get; set; } = null!;
}
