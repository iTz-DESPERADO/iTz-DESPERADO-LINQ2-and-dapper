using LmsLinq.Data;

// Pure C# (.NET 10) in-memory LMS — practice LINQ against real-shaped data.
var db = LmsDb.CreateSeeded(seed: 42);


// Q01

var readyCourses =
    db.CourseList
    .Where(course => course.Code.StartsWith("AI") && course.IsActive && course.CreditHours >= 3 && course.Modules.Any(module => module.IsPublished))
    .Select(course => new
    {
        course.Code,
        course.Title,
        course.CreditHours,
        PublishedModules = course.Modules.Count(module => module.IsPublished)
    })
    .OrderByDescending(course => course.CreditHours)
    .ThenBy(course => course.Title);

PrintTable(readyCourses, ["Course Code", "Course Title", "Credit Hours", "Published Modules"]);


// Q02 

var teachesCsCourses = db.InstructorList
    .SelectMany(
        instructor => instructor.SectionAssignments,
        (instructor, sectionAssignment) => new
        {
            Instructor = instructor,
            Section = sectionAssignment.Section
        })
    .Where(result => result.Section.Term.TermCode == "2026-SPRING"
        && result.Section.Course.Code.StartsWith("CS"))
    .GroupBy(result => result.Instructor)
    .Select(group => new
    {
        Instructor = $"{group.Key.User.FirstName} {group.Key.User.LastName}",
        group.Key.AcademicTitle,
        Sections = group.Count(),
        DifferentCourses = group.Select(result => result.Section.Course.Code)
            .Distinct()
            .Count()
    })
    .OrderByDescending(result => result.Sections);


PrintTable(teachesCsCourses, ["Instructor", "Academic Title", "Sections", "Different Courses"]);


// Q03

var averageList = db.SectionList
    .SelectMany(
        section => section.Enrollments,
        (section, enrollment) => new
        {
            Term = section.Term.TermCode,
            Department = section.Course.Department.Code,
            enrollment.FinalScore
        })
    .Where(result => result.FinalScore != null)
    .GroupBy(result => new
    {
        result.Term,
        result.Department
    })
    .Where(group => group.Count() >= 50)
    .Select(group => new
    {
        group.Key.Term,
        group.Key.Department,
        Graded = group.Count(),
        AverageScore = Math.Round(group.Average(result => result.FinalScore!.Value), 2, MidpointRounding.AwayFromZero)
    })
    .OrderBy(result => result.Term)
    .ThenByDescending(result => result.AverageScore);



PrintTable(averageList, ["Term", "Department", "Graded", "Average Score"]);


// Q04

var studentsOwedMoney =
    db.InvoiceList
    .AggregateBy(
        invoice => invoice.Student,
        (Count: 0, Owed: 0m),
        (accumulator, invoice) => (
            accumulator.Count + 1,
            accumulator.Owed + (invoice.TotalAmount - invoice.PaidAmount)
        )
    )
    .Where(result => result.Value.Owed > 15000m)
    .Select(result => new
    {
        result.Key.StudentNumber,
        StudentName = $"{result.Key.User.FirstName} {result.Key.User.LastName}",
        Invoices = result.Value.Count,
        Owed = result.Value.Owed
    })
    .OrderByDescending(result => result.Owed);



PrintTable(studentsOwedMoney, ["Student Number", "Student Name", "Invoices", "Owed (EGP)"]);


// Q05

var refundCandidates = db.InvoiceList
    .Where(invoice => invoice.Term.TermCode == "2026-SPRING"
        && !invoice.Student.Enrollments.Any(enrollment =>
            enrollment.Section.Term.TermCode == "2026-SPRING"
            && enrollment.EnrollmentStatus.Code == "ENROLLED"))
    .Select(invoice => new
    {
        invoice.InvoiceNumber,
        invoice.Student.StudentNumber,
        Total = invoice.TotalAmount,
        Paid = invoice.PaidAmount
    })
    .OrderByDescending(result => result.Paid);


PrintTable(refundCandidates, ["Invoice Number", "Student Number", "Total (EGP)", "Paid (EGP)"]);


// Q06

var everyAcademicTerms = db.AcademicTermList
    .LeftJoin(
        db.InvoiceList,
        term => term.Id,
        invoice => invoice.TermId,
        (term, invoice) => new
        {
            Term = term.TermCode,
            Invoice = invoice
        })
    .GroupBy(result => result.Term)
    .Select(group => new
    {
        Term = group.Key,
        Invoices = group.Count(result => result.Invoice != null),
        Billed = group.Sum(result => result.Invoice?.TotalAmount ?? 0m),
        Collected = group.Sum(result => result.Invoice?.PaidAmount ?? 0m)
    })
    .OrderBy(result => result.Billed);

PrintTable(everyAcademicTerms, ["Term", "Invoices", "Billed (EGP)", "Collected (EGP)"]);


//var everyAcademicTerms = db.AcademicTermList        هدا الحل التاني
//    .GroupJoin(
//    db.InvoiceList,
//    term => term.Id,
//    invoice => invoice.TermId,
//    (term, invoices) => new
//    {
//        Term = term.TermCode,
//        Invoices = invoices.Count(),
//        Billed = invoices.Sum(invoice => invoice.TotalAmount),
//        Collected = invoices.Sum(invoice => invoice.PaidAmount)
//    }
//    ).OrderBy(result => result.Billed); 


// Q07

var completedStudents = db.SectionList
    .Select(section => new
    {
        Section = section,
        Completed = section.Enrollments
            .Where(enrollment =>
                enrollment.EnrollmentStatus.Code == "COMPLETED")
    })
    .Where(result => result.Completed.Count() >= 10 && result.Completed.All(enroll => enroll.FinalScore >= result.Section.Course.PassingScore))
    .Select(result => new
    {
        result.Section.SectionCode,
        result.Section.Term.TermCode,
        CompletedStudents = result.Completed.Count(),
        LowestScore = result.Completed.Min(enroll => enroll.FinalScore)
    });

PrintTable(completedStudents, ["Section", "Term", "Completed Students", "Lowest Score"]);


// Q08


var failedEnrollments = db.EnrollmentList
    .Where(enroll => enroll.EnrollmentStatus.Code == "FAILED");

var passedEnrollments = db.EnrollmentList
    .Where(enroll => enroll.EnrollmentStatus.Code == "COMPLETED");

var result = failedEnrollments
    .Join(
        passedEnrollments,
        failed => new
        {
            failed.StudentId,
            failed.Section.Course.Id
        },
        passed => new
        {
            passed.StudentId,
            passed.Section.Course.Id
        },
        (failed, passed) => new
        {
            Failed = failed,
            Passed = passed
        })
    .Where(result => result.Passed.Section.Term.StartDate > result.Failed.Section.Term.StartDate)
    .Select(result => new
    {
        result.Failed.Student.StudentNumber,
        result.Failed.Section.Course.Code,
        FailedTerm = result.Failed.Section.Term.TermCode,
        PassedTerm = result.Passed.Section.Term.TermCode,
        result.Passed.FinalScore
    }).DistinctBy(result => new
    {
        result.StudentNumber,
        result.Code
    })
.OrderBy(result => result.StudentNumber);




PrintTable(result, ["Student Number", "Course Code", "Falied In", "Passed In", "Passing Score"]);


// Q09


var completedCourseIds = db.StudentList
    .Where(student => student.StudentNumber == "S202000001")
    .SelectMany(student => student.Enrollments)
    .Where(enroll => enroll.EnrollmentStatus.Code == "COMPLETED")
    .Select(enroll => enroll.Section.Course.Id);

var requiredCourses = db.StudentList
    .Where(student => student.StudentNumber == "S202000001")
    .SelectMany(student => student.Memberships)
    .Where(membership => membership.IsActive
        && membership.Program.IsActive)
    .SelectMany(membership => membership.Program.ProgramCourses)
    .Where(programCourse => programCourse.IsRequired);

var remainingCourses = requiredCourses
    .ExceptBy(
        completedCourseIds,
        programCourse => programCourse.Course.Id
    )
    .Select(programCourse => new
    {
        programCourse.RecommendedTerm,
        CourseCode = programCourse.Course.Code,
        CourseTitle = programCourse.Course.Title
    })
    .OrderBy(result => result.RecommendedTerm)
    .ThenBy(result => result.CourseCode);

PrintTable(remainingCourses, ["Recommended Term", "Course Code", "Course Title"]);

// Q10

var busiestSection = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .Select(section => new
    {
        Section = section,
        StudentsCount = section.Enrollments
            .Count(enroll => enroll.EnrollmentStatusId == 1)
    })
    .Where(result => result.StudentsCount <= result.Section.Capacity)
    .OrderByDescending(result => result.StudentsCount)
    .FirstOrDefault();

if (busiestSection is null)
    return;

var instructors = busiestSection.Section.Instructors
    .Select(assignment => new
    {
        Section = busiestSection.Section.SectionCode,
        Role = "Instructor",
        assignment.Instructor.User.Email
    });

var students = busiestSection.Section.Enrollments
    .Where(enroll => enroll.EnrollmentStatusId == 1)
    .Select(enroll => new
    {
        Section = enroll.Section.SectionCode,
        Role = "Student",
        enroll.Student.User.Email
    });

var eachEmail = instructors.UnionBy(students, person => person.Email);


PrintTable(eachEmail, ["Section", "Role", "Email"]);


// Q11

var passedCourses = db.EnrollmentList
    .Where(enrollment => enrollment.EnrollmentStatusId == 2)
    .ToLookup(enrollment => (
        enrollment.StudentId,
        enrollment.Section.CourseId
    ));

var csStudents = db.SectionList
    .Where(section =>
        section.Term.TermCode == "2026-SPRING" &&
        section.Course.Department.Code == "CS")
    .SelectMany(section => section.Enrollments)
    .Where(enrollment => enrollment.EnrollmentStatusId == 1);

var missingPrerequisites = csStudents
    .SelectMany(enrollment => enrollment.Section.Course.Prerequisites
        .Where(prerequisite =>
            !passedCourses[(
                enrollment.StudentId,
                prerequisite.PrerequisiteCourseId
            )].Any(previous =>
                previous.FinalScore >= prerequisite.MinimumGradePercent))
        .Select(prerequisite => new
        {
            StudentNumber = enrollment.Student.StudentNumber,
            EnrolledCourse = enrollment.Section.Course.Code,
            MissingPrerequisite = prerequisite.PrerequisiteCourse.Code,
            MinimumGrade = prerequisite.MinimumGradePercent
        }))
    .OrderBy(result => result.EnrolledCourse)
    .ThenBy(result => result.StudentNumber);

PrintTable(missingPrerequisites, ["StudentNumber", "EnrolledCourse", "MissingPrerequisite", "MinimumGrade"]);


// Q12

var overCapacity = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .Select(section => new
    {
        Section = section.SectionCode,
        CourseCode = section.Course.Code,
        Capacity = section.Capacity,
        Enrolled = section.Enrollments
            .Count(enroll => enroll.EnrollmentStatus.CountsTowardCapacity)
    })
    .Where(result => result.Enrolled > result.Capacity)
    .Select(result => new
    {
        result.Section,
        result.CourseCode,
        result.Capacity,
        result.Enrolled,
        OverBy = result.Enrolled - result.Capacity
    })
    .ToDictionary(result => result.Section);


PrintTable(overCapacity.Values
    .OrderByDescending(result => result.OverBy)
    .ThenBy(result => result.Section),
    ["Section", "Course Code", "Capacity", "Enrolled", "Over By"]);



// Q13

var grades = db.SectionList
    .Where(section => section.Term.TermCode == "2025-SPRING" &&
                      section.Course.Department.Code == "CS")
    .SelectMany(section => section.Enrollments)
    .Where(enroll => enroll.FinalGrade != null)
    .Select(enroll => enroll.FinalGrade!)
    .ToList();

var gradeDistribution = grades
    .CountBy(grade => grade)
    .Select(result => new
    {
        Grade = result.Key,
        Students = result.Value,
        Percent = $"{(decimal)result.Value / grades.Count * 100:F1}%"
    })
    .OrderBy(result => result.Grade);

PrintTable(gradeDistribution, ["Grade", "Students", "Percent"]);


// Q14

var studyPaths = db.ProgramList
    .Where(program => program.IsActive)
    .Select(program => new
    {
        Code = program.Code,
        StudyPath = program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired)
            .OrderBy(programCourse => programCourse.RecommendedTerm)
            .ThenBy(programCourse => programCourse.Course.Code)
            .Select(programCourse => programCourse.Course.Code)
            .Take(5)
            .Aggregate((current, next) => current + " → " + next)
    })
    .OrderBy(result => result.Code);

PrintTable(studyPaths, ["Program Code", "Study Path"]);


// Q15

var sections = db.CourseList
    .Where(course => course.Department.Code == "CS")
    .Select(course => new
    {
        CourseCode = course.Code,
        Sections = course.Sections
            .Where(section => section.Term.TermCode == "2026-SPRING")
            .ToList()
    })
    .Where(course => course.Sections.Count > 1)
    .Select(course =>
    {
        var busiest = course.Sections
            .MaxBy(section => section.Enrollments.Count)!;

        var quietest = course.Sections
            .MinBy(section => section.Enrollments.Count)!;

        return new
        {
            course.CourseCode,
            BusiestSection = busiest.SectionCode,
            BusiestStudents = busiest.Enrollments.Count,
            QuietestSection = quietest.SectionCode,
            QuietestStudents = quietest.Enrollments.Count
        };
    })
    .OrderBy(result => result.CourseCode);

PrintTable(sections, ["Course Code", "Busiest Section", "Students", "Quietest Section", "Students"]);


// Q16

int seates = 40;

var examSeats = db.SectionList
    .Where(section => section.Course.Code == "CS101" && section.Term.TermCode == "2026-SPRING")
    .SelectMany(section => section.Enrollments)
    .Where(enroll => enroll.EnrollmentStatusId == 1)
    .Select(enroll => new
    {
        enroll.Section.Course.Code,
        StudentNumber = enroll.Student.StudentNumber,
        enroll.Student.User.FirstName,
        enroll.Student.User.LastName
    })
    .OrderBy(result => result.LastName)
    .ThenBy(result => result.FirstName)
    .Chunk(seates);


var seatsResult = examSeats.Select((hall, index) => new    // use index here to give each Hall number 
{
    Hall = $"Hall {index + 1}",
    SeatsUsed = hall.Length,
    FirstStudent = hall.First().StudentNumber,
    LastStudent = hall.Last().StudentNumber
});

PrintTable(seatsResult, ["Hall", "Seats Used", "First Student", "Last Student"]);


// Q17


var GPAleaderboard = db.StudentList
    .OrderByDescending(student => student.CurrentGpa)
    .ThenBy(student => student.StudentNumber)
    .Index()
    .Select(student => new
    {
        Rank = student.Index + 1,
        StudentNumber = student.Item.StudentNumber,
        StudentName = $"{student.Item.User.FirstName} {student.Item.User.LastName}",
        GPA = student.Item.CurrentGpa
    })
    .ToList();

var page3 = GPAleaderboard
    .Skip((3 - 1) * 10)
    .Take(10);

var rank100 = GPAleaderboard.ElementAtOrDefault(99);  // rank 100

if (rank100 != null)
    page3 = page3.Append(rank100);

// add 11 to parameter maxRows to show the rank 100 in leaderBoared .... already in the list because i added with append 
PrintTable(page3, ["Rank", "Student Number", "Student Name", "GPA"]);   



// Q18


var mostGradedCourse = db.CourseList
    .MaxBy(course => course.Sections
        .SelectMany(section => section.Enrollments)
        .Count(enrollment => enrollment.FinalScore != null))!;

var lastFourTerms = mostGradedCourse.Sections
    .SelectMany(section => section.Enrollments)
    .Where(enrollment => enrollment.FinalScore != null)
    .GroupBy(enrollment => enrollment.Section.Term)
    .Select(group => new
    {
        Term = group.Key.TermCode,
        StartDate = group.Key.StartDate,
        AverageScore = group.Average(enrollment =>
            enrollment.FinalScore!.Value)
    })
    .OrderBy(result => result.StartDate)
    .TakeLast(4)
    .ToList();

var termResult = lastFourTerms
    .Zip(lastFourTerms.Skip(1), (previous, current) => new
    {
        CourseCode = mostGradedCourse.Code,
        Term = current.Term,
        AverageScore = current.AverageScore.ToString("F2"),
        Change = (current.AverageScore - previous.AverageScore)
            .ToString("+0.00;-0.00;0.00")
    });

PrintTable(termResult, ["Course Code", "Term", "Average Score", "Change"]);


// Q19

var candidateStudents = db.StudentList
    .Where(student => student.Invoices
        .Any(invoice => invoice.Payments
            .Any(payment => payment.PaymentMethodId == 4)))
    .Select(student => student.Id)
    .ToHashSet();

var invoices = db.InvoiceList
    .Where(invoice => candidateStudents.Contains(invoice.StudentId) &&
                      invoice.TotalAmount > invoice.PaidAmount)
    .GroupBy(invoice => invoice.Student)
    .Select(group => new
    {
        StudentNumber = group.Key.StudentNumber,
        StudentName = $"{group.Key.User.FirstName} {group.Key.User.LastName}",
        OpenInvoices = group.Count(),
        Remaining = group.Sum(invoice =>
            invoice.TotalAmount - invoice.PaidAmount)
    })
    .OrderByDescending(result => result.Remaining);

PrintTable(invoices, ["Student Number", "Student Name", "Open Invoices", "Remaining (EGP)"]);



// Q20

var riskStudents = db.EnrollmentList
    .OrderByDescending(enrollment => enrollment.EnrolledAtUtc)
    .ThenByDescending(enrollment => enrollment.Id)
    .DistinctBy(enrollment => enrollment.StudentId)
    .Where(enrollment =>
        enrollment.EnrollmentStatusId == 3 ||
        enrollment.EnrollmentStatusId == 6)
    .Select(enrollment => new
    {
        StudentNumber = enrollment.Student.StudentNumber,
        CourseCode = enrollment.Section.Course.Code,
        Status = enrollment.EnrollmentStatus.Name,
        EnrolledOn = enrollment.EnrolledAtUtc.ToString("yyyy-MM-dd")
    })
    .OrderBy(result => result.StudentNumber);

PrintTable(riskStudents, ["Student Number", "Course Code", "Status", "Enrolled On"]);


// Q21

var enrollmentsSessions = db.EnrollmentList
    .Where(enroll => enroll.Section.Term.TermCode == "2026-SPRING" &&
                     enroll.AttendanceRecords.Count >= 6)
    .Select(enroll =>
    {
        var sessions = enroll.AttendanceRecords.Count;

        var absences = enroll.AttendanceRecords
            .Count(record => !record.AttendanceStatus.CountsAsPresent);

        var absenceRate = (decimal)absences / sessions * 100;

        return new
        {
            StudentNumber = enroll.Student.StudentNumber,
            Section = enroll.Section.SectionCode,
            Sessions = sessions,
            Absences = absences,
            AbsenceRate = absenceRate
        };
    })
    .Where(result => result.AbsenceRate > 25)
    .OrderByDescending(result => result.AbsenceRate)
    .ThenBy(result => result.StudentNumber)
    .Select(result => new
    {
        result.StudentNumber,
        result.Section,
        result.Sessions,
        result.Absences,
        AbsenceRate = $"{result.AbsenceRate:0.##}%"
    });

PrintTable(enrollmentsSessions, ["Student Number", "Section", "Sessions", "Absences", "Absence Rate"]);


// Q22


var hardestQuestions = db.QuestionList
    .Where(question => question.Choices.Any() && question.AttemptAnswers.Count >= 50)
    .Select(question => new
    {
        question.Id,
        Prompt = question.Prompt.Length > 30 ? $"{question.Prompt[..30]}..." : question.Prompt,
        Answers = question.AttemptAnswers.Count,
        Correct = (decimal)question.AttemptAnswers.Count(answer => answer.SelectedChoice?.IsCorrect == true) / question.AttemptAnswers.Count * 100
    })
    .OrderBy(result => result.Correct)
    .Take(10)
    .Select(result => new
    {
        result.Id,
        result.Prompt,
        result.Answers,
        Correct = $"{result.Correct:F1}%"
    });

PrintTable(hardestQuestions, ["Question Id", "Prompt (first 30 chars)", "Answers", "Correct"]);



// Q23

var instructorWorkload = db.SectionInstructorList
    .Where(assignment =>
        assignment.Section.Term.TermCode == "2026-SPRING")
    .GroupBy(assignment => assignment.Instructor)
    .Select(group => new
    {
        EmployeeNumber = group.Key.EmployeeNumber,

        Instructor = $"{group.Key.User.FirstName} {group.Key.User.LastName}",

        CreditHours = group.Sum(assignment =>
            assignment.Section.Course.CreditHours),

        Sections = group.Count(),

        Students = group.Sum(assignment =>
            assignment.Section.Enrollments.Count(enrollment =>
                enrollment.EnrollmentStatusId == 1))
    })
    .Where(result => result.CreditHours > 12)
    .OrderByDescending(result => result.CreditHours);

PrintTable(instructorWorkload, ["Employee Number", "Instructor", "Credit Hours", "Sections", "Students"]);


// Q24

var paymentsLookup = db.PaymentList
    .Where(payment => payment.PaidAtUtc?.Year == 2025)
    .ToLookup(payment => payment.PaidAtUtc!.Value.Month);

decimal runningTotal = 0;

var monthlyPayments = Enumerable.Range(1, 12)
    .Select(month =>
    {
        var collected = paymentsLookup[month]
            .Sum(payment => payment.Amount);

        runningTotal += collected;

        return new
        {
            Month = new DateTime(2025, month, 1)
                .ToString("MMM", System.Globalization.CultureInfo.InvariantCulture),
            Collected = collected,
            RunningTotal = runningTotal
        };
    })
    .ToList();

PrintTable(monthlyPayments, ["Month", "Collected (EGP)", "Running Total (EGP)"]);


// Q25

var successfulStudents = db.ProgramMembershipList
    .Where(membership => membership.IsActive &&
                         !membership.IsDeleted &&
                         membership.Program.IsActive)
    .Select(membership => new
    {
        Student = membership.Student,
        ProgramCode = membership.Program.Code,
        RequiredCourses = membership.Program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired &&
                                    programCourse.RecommendedTerm == 1)
            .ToList()
    })
    .Where(result => result.RequiredCourses.Count > 0 &&
        result.RequiredCourses.All(programCourse =>
            result.Student.Enrollments.Any(enrollment =>
                enrollment.Section.CourseId == programCourse.CourseId &&
                enrollment.EnrollmentStatusId == 2 &&
                enrollment.FinalScore >= programCourse.Course.PassingScore)))
    .Select(result => new
    {
        result.ProgramCode,
        StudentNumber = result.Student.StudentNumber,
        StudentName = $"{result.Student.User.FirstName} {result.Student.User.LastName}",
        FirstTermCourses = result.RequiredCourses.Count
    })
    .OrderBy(result => result.ProgramCode)
    .ThenBy(result => result.StudentNumber);

PrintTable(successfulStudents, ["Program Code", "Student Number", "Student Name", "First-Term Courses"]);


static void PrintTable<T>(IEnumerable<T> data, string[] columns, int maxRows = 3)
{
    var items = data.ToList();

    if (items.Count == 0)
    {
        Console.WriteLine("No data found.");
        return;
    }

    var properties = typeof(T).GetProperties()
        .Where(property => property.CanRead
            && property.GetIndexParameters().Length == 0
            && property.GetMethod?.IsStatic == false)
        .ToArray();

    if (columns.Length != properties.Length)
        throw new ArgumentException("Invalid number of columns.");

    // Format values
    static string FormatValue(object? value) => value switch
    {
        decimal number => number.ToString("#,##0.##",
            System.Globalization.CultureInfo.InvariantCulture),

        double number => number.ToString("#,##0.##",
            System.Globalization.CultureInfo.InvariantCulture),

        null => "",

        _ => value.ToString() ?? ""
    };

    // Prepare formatted rows
    var rows = items.Take(maxRows)
        .Select(item => properties
            .Select(property => FormatValue(property.GetValue(item)))
            .ToArray())
        .ToList();

    // Calculate column widths
    int[] widths = columns.Select((column, index) =>
        Math.Max(
            column.Length,
            rows.Select(row => row[index].Length)
                .DefaultIfEmpty(0).Max()
        ) + 4
    ).ToArray();

    // Print headers
    Console.ForegroundColor = ConsoleColor.Cyan;

    for (int i = 0; i < columns.Length; i++)
        Console.Write(columns[i].PadRight(widths[i]));

    Console.ResetColor();
    Console.WriteLine();
    Console.WriteLine(new string('-', widths.Sum()));

    // Print values
    foreach (var row in rows)
    {
        for (int i = 0; i < row.Length; i++)
            Console.Write(row[i].PadRight(widths[i]));

        Console.WriteLine();
    }

    // Print remaining rows count
    if (items.Count > maxRows)
    {
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine($"... {items.Count - maxRows} more rows");
        Console.ResetColor();
    }


    Console.WriteLine("\n\n\n");
}