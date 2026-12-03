namespace BMPatel.Domain.Security;

public static class RoleCodes
{
    public const string Owner = "OWNER", Head = "HEAD", Teacher = "TEACHER", Helper = "HELPER", Student = "STUDENT";
}

/// <summary>Every permission in the system. API endpoints and menu pages both use these codes.</summary>
public static class Perms
{
    public const string
        DashboardView = "dashboard.view",
        MastersView = "masters.view", MastersManage = "masters.manage",
        StudentsView = "students.view", StudentsManage = "students.manage",
        TeachersView = "teachers.view", TeachersManage = "teachers.manage",
        UsersManage = "users.manage", RolesManage = "roles.manage",
        PatternsManage = "patterns.manage",
        QuestionsView = "questions.view", QuestionsCreate = "questions.create", QuestionsAnswers = "questions.answers",
        QuestionsReview = "questions.review", QuestionsApprove = "questions.approve", QuestionsAllSubjects = "questions.allsubjects",
        ExamsView = "exams.view", ExamsCreate = "exams.create", ExamsApprove = "exams.approve", ExamsAll = "exams.all",
        KeysView = "answerkeys.view", KeysRevise = "answerkeys.revise", KeysApprove = "answerkeys.approve",
        PapersPrint = "papers.print",
        OmrTemplates = "omr.templates", OmrPrint = "omr.print",
        ScanView = "scan.view", ScanUpload = "scan.upload", ScanReview = "scan.review", ScanApprove = "scan.approve", ScannerConfig = "scan.config",
        ResultsView = "results.view", ResultsEvaluate = "results.evaluate", ResultsVerify = "results.verify", ResultsPublish = "results.publish",
        AnalyticsView = "analytics.view", ReportsExport = "reports.export",
        AuditView = "audit.view", SettingsManage = "settings.manage",
        SelfResults = "self.results";

    public static readonly (string Code, string Module, string Name)[] All =
    [
        (DashboardView, "Dashboard", "View dashboard"),
        (MastersView, "Masters", "View academic masters"), (MastersManage, "Masters", "Add, edit and delete academic masters"),
        (StudentsView, "Students", "View students"), (StudentsManage, "Students", "Add, edit, import and delete students"),
        (TeachersView, "Teachers", "View teachers"), (TeachersManage, "Teachers", "Add, edit and delete teachers"),
        (UsersManage, "Administration", "Manage user accounts"), (RolesManage, "Administration", "Manage roles and permissions"),
        (AuditView, "Administration", "View the audit log"), (SettingsManage, "Administration", "Change application settings"),
        (PatternsManage, "Examinations", "Manage exam types and patterns"),
        (QuestionsView, "Question bank", "View questions"), (QuestionsCreate, "Question bank", "Create and edit questions"),
        (QuestionsAnswers, "Question bank", "See correct answers"), (QuestionsReview, "Question bank", "Review submitted questions"),
        (QuestionsApprove, "Question bank", "Approve and release questions"), (QuestionsAllSubjects, "Question bank", "Work with all subjects"),
        (ExamsView, "Examinations", "View examinations"), (ExamsCreate, "Examinations", "Create and edit draft examinations"),
        (ExamsApprove, "Examinations", "Approve and lock papers, generate sets"), (ExamsAll, "Examinations", "Work with examinations of all subjects"),
        (KeysView, "Answer keys", "View answer keys"), (KeysRevise, "Answer keys", "Request an answer key revision"), (KeysApprove, "Answer keys", "Approve answer keys"),
        (PapersPrint, "Printing", "Print question papers"), (OmrTemplates, "OMR", "Design OMR templates"), (OmrPrint, "OMR", "Generate and print OMR sheets"),
        (ScanView, "Scanning", "View scan batches"), (ScanUpload, "Scanning", "Upload, process and reprocess scans"),
        (ScanReview, "Scanning", "Correct uncertain readings"), (ScanApprove, "Scanning", "Approve manual corrections"), (ScannerConfig, "Scanning", "Manage scanner settings"),
        (ResultsView, "Results", "View results before publishing"), (ResultsEvaluate, "Results", "Run evaluation"),
        (ResultsVerify, "Results", "Verify results"), (ResultsPublish, "Results", "Publish results"),
        (AnalyticsView, "Analytics", "View analytics"), (ReportsExport, "Analytics", "Export reports"),
        (SelfResults, "Student portal", "View own published results"),
    ];

    public static readonly Dictionary<string, string[]> Defaults = new()
    {
        [RoleCodes.Owner] = All.Select(p => p.Code).Where(c => c != SelfResults).ToArray(),
        [RoleCodes.Head] =
        [
            DashboardView, MastersView, MastersManage, StudentsView, StudentsManage, TeachersView, TeachersManage, PatternsManage,
            QuestionsView, QuestionsCreate, QuestionsAnswers, QuestionsReview, QuestionsApprove, QuestionsAllSubjects,
            ExamsView, ExamsCreate, ExamsApprove, ExamsAll, KeysView, KeysRevise, KeysApprove, PapersPrint, OmrTemplates, OmrPrint,
            ScanView, ScanUpload, ScanReview, ScanApprove, ScannerConfig, ResultsView, ResultsEvaluate, ResultsVerify, ResultsPublish,
            AnalyticsView, ReportsExport, AuditView,
        ],
        [RoleCodes.Teacher] =
        [
            DashboardView, MastersView, StudentsView, QuestionsView, QuestionsCreate, QuestionsAnswers, ExamsView, ExamsCreate,
            KeysView, KeysRevise, ResultsView, AnalyticsView, ReportsExport,
        ],
        [RoleCodes.Helper] = [DashboardView, MastersView, StudentsView, ExamsView, ExamsAll, PapersPrint, OmrPrint, ScanView, ScanUpload, ScanReview],
        [RoleCodes.Student] = [DashboardView, SelfResults],
    };
}
