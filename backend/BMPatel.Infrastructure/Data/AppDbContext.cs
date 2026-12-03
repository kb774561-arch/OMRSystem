using System.Linq.Expressions;
using System.Reflection;
using BMPatel.Application.Common;
using BMPatel.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace BMPatel.Infrastructure.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser? me = null) : DbContext(options), IAppDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();
    public DbSet<SchoolClass> Classes => Set<SchoolClass>();
    public DbSet<Division> Divisions => Set<Division>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<TeacherSubject> TeacherSubjects => Set<TeacherSubject>();
    public DbSet<Question> QuestionBank => Set<Question>();
    public DbSet<QuestionOption> QuestionOptions => Set<QuestionOption>();
    public DbSet<QuestionApproval> QuestionApprovals => Set<QuestionApproval>();
    public DbSet<ExamType> ExamTypes => Set<ExamType>();
    public DbSet<ExamPatternVersion> ExamPatternVersions => Set<ExamPatternVersion>();
    public DbSet<ExamPatternSection> ExamPatternSections => Set<ExamPatternSection>();
    public DbSet<Examination> Examinations => Set<Examination>();
    public DbSet<ExaminationBatch> ExaminationBatches => Set<ExaminationBatch>();
    public DbSet<ExaminationSubject> ExaminationSubjects => Set<ExaminationSubject>();
    public DbSet<ExaminationQuestion> ExaminationQuestions => Set<ExaminationQuestion>();
    public DbSet<PaperSet> PaperSets => Set<PaperSet>();
    public DbSet<PaperSetQuestion> PaperSetQuestions => Set<PaperSetQuestion>();
    public DbSet<PaperSetOptionMapping> PaperSetOptionMappings => Set<PaperSetOptionMapping>();
    public DbSet<AnswerKey> AnswerKeys => Set<AnswerKey>();
    public DbSet<AnswerKeyEntry> AnswerKeyEntries => Set<AnswerKeyEntry>();
    public DbSet<OmrTemplate> OmrTemplates => Set<OmrTemplate>();
    public DbSet<OmrTemplateVersion> OmrTemplateVersions => Set<OmrTemplateVersion>();
    public DbSet<OmrSheet> OmrSheets => Set<OmrSheet>();
    public DbSet<ScannerDevice> ScannerDevices => Set<ScannerDevice>();
    public DbSet<ScanBatch> ScanBatches => Set<ScanBatch>();
    public DbSet<ScanFile> ScanFiles => Set<ScanFile>();
    public DbSet<ScanResult> ScanResults => Set<ScanResult>();
    public DbSet<DetectedResponse> DetectedResponses => Set<DetectedResponse>();
    public DbSet<ScanException> ScanExceptions => Set<ScanException>();
    public DbSet<ScanReview> ScanReviews => Set<ScanReview>();
    public DbSet<EvaluationRun> EvaluationRuns => Set<EvaluationRun>();
    public DbSet<StudentResult> StudentResults => Set<StudentResult>();
    public DbSet<SubjectResult> SubjectResults => Set<SubjectResult>();
    public DbSet<StudentAnswer> StudentAnswers => Set<StudentAnswer>();
    public DbSet<ResultApproval> ResultApprovals => Set<ResultApproval>();

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
        c.Properties<decimal>().HavePrecision(10, 4);
        c.Properties<string>().HaveMaxLength(300);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        foreach (var t in b.Model.GetEntityTypes().ToList())
        {
            // Foreign keys never cascade by default: exam history must not vanish with a parent row.
            foreach (var fk in t.GetForeignKeys()) fk.DeleteBehavior = DeleteBehavior.Restrict;
            if (!typeof(AuditableEntity).IsAssignableFrom(t.ClrType)) continue;
            b.Entity(t.ClrType).Property(nameof(AuditableEntity.RowVersion)).IsRowVersion();
            var p = Expression.Parameter(t.ClrType, "e");
            b.Entity(t.ClrType).HasQueryFilter(Expression.Lambda(Expression.Not(Expression.Property(p, nameof(AuditableEntity.IsDeleted))), p));
        }
        const string live = "is_deleted = false";
        b.Entity<User>(e => { e.HasIndex(x => x.UserName).IsUnique().HasFilter(live); e.HasIndex(x => x.Email); e.Property(x => x.PasswordHash).HasMaxLength(500); });
        b.Entity<Role>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<Permission>().HasIndex(x => x.Code).IsUnique();
        b.Entity<RolePermission>().HasKey(x => new { x.RoleId, x.PermissionId });
        b.Entity<TeacherSubject>().HasKey(x => new { x.TeacherId, x.SubjectId });
        b.Entity<ExaminationBatch>().HasKey(x => new { x.ExaminationId, x.BatchId });
        b.Entity<RefreshToken>(e => { e.HasIndex(x => x.TokenHash).IsUnique(); e.HasIndex(x => x.FamilyId); e.HasIndex(x => x.UserId); });
        b.Entity<PasswordResetToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<AuditLog>(e => { e.HasIndex(x => x.At); e.HasIndex(x => new { x.EntityType, x.EntityId }); e.HasIndex(x => x.UserId); e.Property(x => x.Summary).HasMaxLength(2000); e.Property(x => x.Changes).HasColumnType("jsonb"); });
        b.Entity<ApplicationSetting>(e => { e.HasIndex(x => x.Key).IsUnique(); e.Property(x => x.Value).HasMaxLength(4000); });
        b.Entity<Notification>(e => { e.HasIndex(x => new { x.UserId, x.ReadAt }); e.Property(x => x.Message).HasMaxLength(1000); });
        b.Entity<AcademicYear>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<SchoolClass>(e => { e.ToTable("classes"); e.HasIndex(x => x.Code).IsUnique().HasFilter(live); });
        b.Entity<Division>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<Batch>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<Subject>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<Chapter>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<Topic>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<Teacher>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<ExamType>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<ScannerDevice>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<OmrTemplate>().HasIndex(x => x.Code).IsUnique().HasFilter(live);
        b.Entity<Student>(e => { e.HasIndex(x => new { x.AcademicYearId, x.RollNumber }).IsUnique().HasFilter(live); e.HasIndex(x => x.AdmissionNumber).IsUnique().HasFilter(live); e.HasIndex(x => x.FullName); });
        b.Entity<Question>(e =>
        {
            e.ToTable("question_bank", t => t.HasCheckConstraint("ck_question_correct", "correct_option in ('A','B','C','D')"));
            e.HasIndex(x => x.QuestionNo).IsUnique(); e.HasIndex(x => new { x.SubjectId, x.Status, x.Language });
            e.Property(x => x.Text).HasMaxLength(4000); e.Property(x => x.Explanation).HasMaxLength(4000); e.Property(x => x.Formula).HasMaxLength(2000); e.Property(x => x.CorrectOption).HasMaxLength(1);
            e.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Approvals).WithOne().HasForeignKey(x => x.QuestionId);
        });
        b.Entity<QuestionOption>(e => { e.Property(x => x.Text).HasMaxLength(1000); e.Property(x => x.Label).HasMaxLength(1); e.HasIndex(x => new { x.QuestionId, x.Label }).IsUnique(); });
        b.Entity<QuestionApproval>().Property(x => x.Remarks).HasMaxLength(1000);
        b.Entity<ExamPatternVersion>(e => { e.HasIndex(x => new { x.ExamTypeId, x.Year, x.Version }).IsUnique(); e.Property(x => x.Notes).HasMaxLength(2000); e.HasMany(x => x.Sections).WithOne().HasForeignKey(x => x.PatternVersionId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<Examination>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique(); e.HasIndex(x => new { x.Status, x.ExamDate }); e.HasIndex(x => x.SeriesName); e.Property(x => x.Instructions).HasMaxLength(4000);
            e.HasMany(x => x.Batches).WithOne().HasForeignKey(x => x.ExaminationId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Subjects).WithOne().HasForeignKey(x => x.ExaminationId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Questions).WithOne().HasForeignKey(x => x.ExaminationId);
            e.ToTable(t => t.HasCheckConstraint("ck_exam_sets", "number_of_sets between 1 and 26"));
        });
        b.Entity<ExaminationSubject>().HasIndex(x => new { x.ExaminationId, x.SubjectId }).IsUnique();
        b.Entity<ExaminationQuestion>(e => { e.HasIndex(x => new { x.ExaminationId, x.QuestionId }).IsUnique(); e.Property(x => x.SnapshotJson).HasColumnType("jsonb"); });
        b.Entity<PaperSet>(e => { e.HasIndex(x => new { x.ExaminationId, x.SetCode, x.Version }).IsUnique(); e.HasIndex(x => x.PaperCode).IsUnique(); e.Property(x => x.SetCode).HasMaxLength(1); e.HasMany(x => x.Questions).WithOne().HasForeignKey(x => x.PaperSetId); });
        b.Entity<PaperSetQuestion>(e => { e.HasIndex(x => new { x.PaperSetId, x.Position }).IsUnique(); e.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.PaperSetQuestionId); });
        b.Entity<PaperSetOptionMapping>(e => { e.Property(x => x.DisplayLabel).HasMaxLength(1); e.Property(x => x.OriginalLabel).HasMaxLength(1); e.HasIndex(x => new { x.PaperSetQuestionId, x.DisplayLabel }).IsUnique(); e.HasIndex(x => new { x.PaperSetQuestionId, x.OriginalLabel }).IsUnique(); });
        b.Entity<AnswerKey>(e => { e.HasIndex(x => new { x.PaperSetId, x.Version }).IsUnique(); e.HasIndex(x => x.ExaminationId); e.Property(x => x.Reason).HasMaxLength(1000); e.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.AnswerKeyId); });
        b.Entity<AnswerKeyEntry>(e => { e.HasIndex(x => new { x.AnswerKeyId, x.Position }).IsUnique(); e.Property(x => x.CorrectOptions).HasMaxLength(5); });
        b.Entity<OmrTemplate>().HasMany(x => x.Versions).WithOne(v => v.OmrTemplate).HasForeignKey(v => v.OmrTemplateId);
        b.Entity<OmrTemplateVersion>(e => { e.HasIndex(x => new { x.OmrTemplateId, x.Version }).IsUnique(); e.Property(x => x.LayoutJson).HasColumnType("text").HasMaxLength(2000000); });
        b.Entity<OmrSheet>(e => { e.HasIndex(x => x.SheetNo).IsUnique(); e.HasIndex(x => new { x.ExaminationId, x.StudentId }).IsUnique().HasFilter("student_id is not null and is_preprinted and status <> 'Void' and is_deleted = false"); });
        b.Entity<ScanBatch>().HasIndex(x => x.BatchNo).IsUnique();
        b.Entity<ScanFile>(e => { e.HasIndex(x => x.Sha256); e.HasIndex(x => x.Status); e.Property(x => x.Error).HasMaxLength(1000); });
        b.Entity<ScanResult>(e =>
        {
            e.HasIndex(x => new { x.OmrSheetId, x.SheetPageNo }).IsUnique().HasFilter("is_active and omr_sheet_id is not null and is_deleted = false");
            e.HasIndex(x => new { x.ScanFileId, x.FilePageNo }).IsUnique(); e.HasIndex(x => new { x.ExaminationId, x.Status }); e.HasIndex(x => x.ScanBatchId);
            e.Property(x => x.QualityJson).HasColumnType("jsonb"); e.Property(x => x.ProcessingLog).HasColumnType("text").HasMaxLength(100000);
            e.HasMany(x => x.Responses).WithOne().HasForeignKey(x => x.ScanResultId); e.HasMany(x => x.Exceptions).WithOne().HasForeignKey(x => x.ScanResultId); e.HasMany(x => x.Reviews).WithOne(x => x.ScanResult).HasForeignKey(x => x.ScanResultId);
        });
        b.Entity<DetectedResponse>(e => { e.HasIndex(x => new { x.ScanResultId, x.QuestionNo }).IsUnique(); e.Property(x => x.BubblesJson).HasColumnType("jsonb"); });
        b.Entity<ScanException>().Property(x => x.Message).HasMaxLength(1000);
        b.Entity<ScanReview>(e => { e.Property(x => x.Reason).HasMaxLength(1000); e.HasIndex(x => x.Status); });
        b.Entity<EvaluationRun>(e => { e.HasIndex(x => new { x.ExaminationId, x.RunNo }).IsUnique(); e.HasIndex(x => x.ExaminationId).IsUnique().HasFilter("is_current").HasDatabaseName("ux_evaluation_runs_current"); e.Property(x => x.Reason).HasMaxLength(1000); });
        b.Entity<StudentResult>(e =>
        {
            // One student can hold only one active result per examination, and one result per run.
            e.HasIndex(x => new { x.ExaminationId, x.StudentId }).IsUnique().HasFilter("is_active and is_deleted = false");
            e.HasIndex(x => new { x.EvaluationRunId, x.StudentId }).IsUnique(); e.HasIndex(x => x.StudentId);
            e.HasMany(x => x.SubjectResults).WithOne().HasForeignKey(x => x.StudentResultId); e.HasMany(x => x.Answers).WithOne(x => x.StudentResult).HasForeignKey(x => x.StudentResultId);
        });
        b.Entity<StudentAnswer>(e => { e.HasIndex(x => new { x.StudentResultId, x.Position }).IsUnique(); e.HasIndex(x => x.QuestionId); e.Property(x => x.Marked).HasMaxLength(5); e.Property(x => x.MarkedOriginal).HasMaxLength(5); e.Property(x => x.CorrectOptions).HasMaxLength(5); });
        b.Entity<ResultApproval>().Property(x => x.Remarks).HasMaxLength(1000);
    }

    public override int SaveChanges(bool a) => throw new NotSupportedException("Use SaveChangesAsync.");
    public override Task<int> SaveChangesAsync(bool acceptAll, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var logs = new List<AuditLog>();
        foreach (var e in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            if (e.Entity is AuditableEntity a)
            {
                if (e.State == EntityState.Added) { a.CreatedAt = a.CreatedAt == default ? now : a.CreatedAt; a.CreatedBy ??= me?.UserId; }
                else if (e.State == EntityState.Modified) { a.UpdatedAt = now; a.UpdatedBy = me?.UserId ?? a.UpdatedBy; }
            }
            // Rows written by the system itself (seeding, scanning) are not logged one by one.
            if (me?.UserId is null || e.Metadata.ClrType.GetCustomAttribute<NoAuditAttribute>() is not null) continue;
            if (Describe(e, now) is { } log) logs.Add(log);
        }
        AuditLogs.AddRange(logs);
        return base.SaveChangesAsync(acceptAll, ct);
    }

    private static readonly HashSet<string> Hidden = ["PasswordHash", "SecurityStamp", "CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy", "RowVersion", "LayoutJson", "CorrectOption", "Explanation", "LastLoginAt"];
    private AuditLog? Describe(EntityEntry e, DateTime now)
    {
        var softDelete = e.Entity is AuditableEntity && e.State == EntityState.Modified && e.Property(nameof(AuditableEntity.IsDeleted)) is { IsModified: true, CurrentValue: true };
        var changes = new Dictionary<string, object?[]>();
        if (e.State == EntityState.Modified)
            foreach (var p in e.Properties.Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue)))
                if (Hidden.Contains(p.Metadata.Name)) { if (p.Metadata.Name is "CorrectOption") changes[p.Metadata.Name] = ["(hidden)", "(hidden)"]; } else changes[p.Metadata.Name] = [p.OriginalValue, p.CurrentValue];
        if (e.State == EntityState.Modified && changes.Count == 0) return null;
        var key = string.Join('/', e.Metadata.FindPrimaryKey()!.Properties.Select(p => e.Property(p.Name).CurrentValue));
        return new()
        {
            At = now, UserId = me!.UserId, UserName = me.UserName, IpAddress = me.Ip, EntityType = e.Metadata.ClrType.Name, EntityId = key,
            Action = softDelete ? "Delete" : e.State switch { EntityState.Added => "Create", EntityState.Deleted => "Delete", _ => "Update" }, Changes = changes.Count == 0 ? null : AppJson.To(changes),
        };
    }
}
