using System.Security.Cryptography;
using BMPatel.Application.Common;
using BMPatel.Application.Documents;
using BMPatel.Application.Exams;
using BMPatel.Domain.Entities;
using BMPatel.Domain.Security;
using BMPatel.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace BMPatel.Application.Scanning;

public class ScanService(IAppDbContext db, ICurrentUser me, IFileStorage files, IExcelService excel, IAuditService audit, ISettings settings, IOmrWorker worker, ExamService exams)
{
    private static readonly string[] Allowed = [".pdf", ".png", ".jpg", ".jpeg", ".tif", ".tiff"];

    // ---------- batches ----------
    private IQueryable<BatchRow> BatchRows() => db.Set<ScanBatch>().AsNoTracking().Select(b => new BatchRow
    {
        Id = b.Id, Version = b.RowVersion, BatchNo = b.BatchNo, ExaminationId = b.ExaminationId, ExamCode = b.Examination.Code, ExamName = b.Examination.Name, ScannerDeviceId = b.ScannerDeviceId, ScannerName = b.ScannerDevice == null ? null : b.ScannerDevice.Name, Status = b.Status, Notes = b.Notes,
        Files = b.Files.Count, FilesPending = b.Files.Count(f => f.Status == FileStatus.Queued || f.Status == FileStatus.Processing), FilesFailed = b.Files.Count(f => f.Status == FileStatus.Failed), PagesTotal = b.Files.Sum(f => f.PageCount), PagesDone = b.Files.Sum(f => f.PagesDone),
        Total = db.Set<ScanResult>().Count(r => r.ScanBatchId == b.Id), Processed = db.Set<ScanResult>().Count(r => r.ScanBatchId == b.Id && r.Status == ScanStatus.Processed), NeedsReview = db.Set<ScanResult>().Count(r => r.ScanBatchId == b.Id && r.Status == ScanStatus.NeedsReview),
        Failed = db.Set<ScanResult>().Count(r => r.ScanBatchId == b.Id && r.Status == ScanStatus.Failed), Duplicate = db.Set<ScanResult>().Count(r => r.ScanBatchId == b.Id && r.Status == ScanStatus.Duplicate),
        UnknownRoll = db.Set<ScanResult>().Count(r => r.ScanBatchId == b.Id && r.Exceptions.Any(x => x.Type == ExceptionType.UnknownRoll && x.ResolvedAt == null)),
        MultipleMarks = db.Set<ScanResult>().Count(r => r.ScanBatchId == b.Id && r.IsActive && r.Responses.Any(x => x.FinalClass == ResponseClass.Multiple)),
        CreatedByName = db.Set<User>().Where(u => u.Id == b.CreatedBy).Select(u => u.FullName).FirstOrDefault(), CreatedAt = b.CreatedAt,
    });
    public Task<PagedResult<BatchRow>> BatchesAsync(PageRequest r, CancellationToken ct) => BatchRows().PageAsync(r, ["BatchNo", "ExamCode", "ExamName"], "-createdAt", ct);
    public async Task<byte[]> BatchesExportAsync(PageRequest r, CancellationToken ct) => ExcelRows.Export(excel, "Scan batches", await BatchRows().AllAsync(r, ["BatchNo", "ExamCode", "ExamName"], "-createdAt", ct));
    public async Task<BatchRow> BatchAsync(Guid id, CancellationToken ct) => await BatchRows().FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException("Scan batch");
    public Task<List<FileRow>> FilesAsync(Guid batchId, CancellationToken ct) => db.Set<ScanFile>().AsNoTracking().Where(f => f.ScanBatchId == batchId).OrderByDescending(f => f.CreatedAt)
        .Select(f => new FileRow { Id = f.Id, Version = f.RowVersion, OriginalName = f.OriginalName, SizeBytes = f.SizeBytes, PageCount = f.PageCount, PagesDone = f.PagesDone, Attempts = f.Attempts, Status = f.Status, Error = f.Error, CreatedAt = f.CreatedAt }).ToListAsync(ct);

    public async Task<BatchRow> CreateBatchAsync(BatchInput i, CancellationToken ct)
    {
        await exams.RequireAccessAsync(i.ExaminationId, ct);
        var e = await db.Set<Examination>().GetAsync(i.ExaminationId, ct);
        if (e.LockedAt is null || e.Status == ExamStatus.Cancelled) throw new BusinessException("Only a locked examination can be scanned.");
        if (e.Status is ExamStatus.Verified or ExamStatus.Published && !me.Has(Perms.ScanApprove)) throw new BusinessException("The results are already verified. Ask the Science Head to add late sheets.");
        if (e.OmrTemplateVersionId is null) throw new BusinessException("This examination has no OMR template.");
        if (i.ScannerDeviceId is { } sid && !await db.Set<ScannerDevice>().AnyAsync(s => s.Id == sid && s.IsActive, ct)) throw new FieldErrorException("scannerDeviceId", "Select an active scanner.");
        var prefix = $"SB-{DateTime.UtcNow:yyyyMMdd}-";
        var n = await db.Set<ScanBatch>().IgnoreQueryFilters().CountAsync(b => b.BatchNo.StartsWith(prefix), ct) + 1;
        var b = new ScanBatch { BatchNo = prefix + n.ToString("D3"), ExaminationId = e.Id, ScannerDeviceId = i.ScannerDeviceId, Notes = i.Notes };
        if (e.Status == ExamStatus.Locked) e.Status = ExamStatus.Scanning;
        db.Set<ScanBatch>().Add(b);
        audit.Log("StartBatch", "ScanBatch", b.Id, $"Scan batch {b.BatchNo} started for {e.Code}");
        await db.SaveChangesAsync(ct);
        return await BatchAsync(b.Id, ct);
    }
    public async Task CloseBatchAsync(Guid id, CancellationToken ct)
    {
        var b = await db.Set<ScanBatch>().GetAsync(id, ct);
        if (await db.Set<ScanFile>().AnyAsync(f => f.ScanBatchId == id && (f.Status == FileStatus.Queued || f.Status == FileStatus.Processing), ct)) throw new BusinessException("Some files are still being processed.");
        b.Status = BatchStatus.Closed;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Stores the file and queues it. The same file sent twice for one exam is marked Duplicate and not read again.</summary>
    public async Task<FileRow> AddFileAsync(Guid batchId, string name, byte[] content, CancellationToken ct)
    {
        var b = await db.Set<ScanBatch>().GetAsync(batchId, ct);
        if (b.Status == BatchStatus.Closed) throw new BusinessException("This batch is closed.");
        var ext = Path.GetExtension(name).ToLowerInvariant();
        if (!Allowed.Contains(ext) || !LooksLike(ext, content)) throw new FieldErrorException("files", $"{name}: only PDF, PNG, JPEG and TIFF files are accepted.");
        var maxMb = int.TryParse(await settings.GetAsync("scan.maxFileMb", ct), out var m) ? m : 100;
        if (content.Length > maxMb * 1024L * 1024L) throw new FieldErrorException("files", $"{name} is larger than {maxMb} MB.");
        var sha = Convert.ToHexString(SHA256.HashData(content));
        var dup = await db.Set<ScanFile>().Include(f => f.ScanBatch).FirstOrDefaultAsync(f => f.Sha256 == sha && f.ScanBatch.ExaminationId == b.ExaminationId && f.Status != FileStatus.Duplicate, ct);
        var file = new ScanFile { ScanBatchId = batchId, OriginalName = Path.GetFileName(name), Sha256 = sha, SizeBytes = content.Length };
        if (dup is not null) { file.Status = FileStatus.Duplicate; file.StoragePath = dup.StoragePath; file.Error = $"Same file as {dup.OriginalName} in batch {dup.ScanBatch.BatchNo}."; }
        else { file.StoragePath = await files.SaveAsync("scans", "scan" + ext, content, ct); b.Status = BatchStatus.Processing; }
        db.Set<ScanFile>().Add(file);
        await db.SaveChangesAsync(ct);
        return (await FilesAsync(batchId, ct)).First(f => f.Id == file.Id);
    }
    /// <summary>Checks the first bytes, so a renamed file cannot pass as a scan.</summary>
    public static bool LooksLike(string ext, byte[] c) => c.Length > 8 && ext switch
    {
        ".pdf" => c.AsSpan(0, Math.Min(1024, c.Length)).IndexOf("%PDF-"u8) >= 0,
        ".png" => c.AsSpan(0, 4).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }),
        ".jpg" or ".jpeg" => c[0] == 0xFF && c[1] == 0xD8 && c[2] == 0xFF,
        ".tif" or ".tiff" => c.AsSpan(0, 4).SequenceEqual("II*\0"u8) || c.AsSpan(0, 4).SequenceEqual("MM\0*"u8),
        _ => false,
    };
    public async Task RetryFileAsync(Guid fileId, CancellationToken ct)
    {
        var f = await db.Set<ScanFile>().Include(x => x.ScanBatch).GetAsync(fileId, ct);
        if (f.Status != FileStatus.Failed) throw new BusinessException("Only failed files can be processed again.");
        f.Status = FileStatus.Queued; f.Error = null; f.ScanBatch.Status = BatchStatus.Processing;
        await db.SaveChangesAsync(ct);
    }

    // ---------- background processing ----------
    /// <summary>Puts back files that were being processed when the server stopped.</summary>
    public Task RecoverAsync(CancellationToken ct) => db.Set<ScanFile>().Where(f => f.Status == FileStatus.Processing).ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, FileStatus.Queued), ct);

    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        var id = await db.Set<ScanFile>().Where(f => f.Status == FileStatus.Queued).OrderBy(f => f.CreatedAt).Select(f => (Guid?)f.Id).FirstOrDefaultAsync(ct);
        if (id is null) return false;
        // Claim the file. If another worker took it first, nothing is updated.
        if (await db.Set<ScanFile>().Where(f => f.Id == id && f.Status == FileStatus.Queued).ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, FileStatus.Processing), ct) == 0) return true;
        db.ChangeTracker.Clear();
        var file = await db.Set<ScanFile>().Include(f => f.ScanBatch).ThenInclude(b => b.ScannerDevice).GetAsync(id.Value, ct);
        try
        {
            file.Attempts++;
            var bytes = await files.ReadAsync(file.StoragePath, ct);
            if (file.PageCount == 0) file.PageCount = await worker.PageCountAsync(bytes, file.StoragePath, ct);
            await db.SaveChangesAsync(ct);
            for (var page = file.PagesDone + 1; page <= file.PageCount; page++)
            {
                // If the server stopped halfway through this page, reuse its record so the page is never stored twice.
                var half = await db.Set<ScanResult>().Where(x => x.ScanFileId == file.Id && x.FilePageNo == page).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
                await ProcessPageAsync(file, bytes, page, half is { } h ? await LoadAsync(h, ct) : null, ct);
                file.PagesDone = page;
                await db.SaveChangesAsync(ct);
            }
            file.Status = FileStatus.Done; file.Error = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            db.ChangeTracker.Clear();
            file = await db.Set<ScanFile>().Include(f => f.ScanBatch).GetAsync(id.Value, ct);
            file.Status = FileStatus.Failed; file.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
        }
        await db.SaveChangesAsync(ct);
        if (!await db.Set<ScanFile>().AnyAsync(f => f.ScanBatchId == file.ScanBatchId && (f.Status == FileStatus.Queued || f.Status == FileStatus.Processing), ct))
            await db.Set<ScanBatch>().Where(b => b.Id == file.ScanBatchId && b.Status == BatchStatus.Processing).ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BatchStatus.Completed), ct);
        return true;
    }

    private async Task ProcessPageAsync(ScanFile file, byte[] bytes, int page, ScanResult? redo, CancellationToken ct)
    {
        var e = await db.Set<Examination>().AsNoTracking().Include(x => x.OmrTemplateVersion).GetAsync(file.ScanBatch.ExaminationId, ct);
        var dev = file.ScanBatch.ScannerDevice ?? new ScannerDevice();
        var opt = new WorkerOptions((double)dev.FillThreshold, (double)dev.BlankThreshold, (double)dev.MinConfidence, e.TotalQuestions);
        var w = await worker.ProcessAsync(bytes, file.StoragePath, page, AppJson.From<OmrLayout>(e.OmrTemplateVersion!.LayoutJson), opt, ct);
        var r = redo;
        if (r is null) { r = new ScanResult { ExaminationId = e.Id, ScanBatchId = file.ScanBatchId, ScanFileId = file.Id, FilePageNo = page }; db.Set<ScanResult>().Add(r); }
        else
        {
            r.Attempt++; r.IsActive = false; r.OmrSheetId = null; r.StudentId = null; r.PaperSetId = null; r.SheetPageNo = null; r.DetectedRoll = null; r.DetectedSet = null; r.DetectedSheetNo = null;
            db.Set<DetectedResponse>().RemoveRange(r.Responses); r.Responses.Clear();
            foreach (var x in r.Exceptions.Where(x => x.ResolvedAt is null)) { x.ResolvedAt = DateTime.UtcNow; x.Resolution = "Reprocessed"; }
            await db.SaveChangesAsync(ct);
        }
        r.ProcessingLog = string.Join('\n', w.Log); r.QualityJson = w.Quality?.GetRawText(); r.Confidence = (decimal)Math.Round(w.Confidence, 4);
        if (w.OriginalJpeg is { } oj) r.OriginalImagePath = await files.SaveAsync("scan-pages", "original.jpg", Convert.FromBase64String(oj), ct);
        if (w.NormalizedJpeg is { } nj) { r.NormalizedImagePath = await files.SaveAsync("scan-pages", "normal.jpg", Convert.FromBase64String(nj), ct); r.PixelsPerMm = (decimal)w.PxPerMm; }
        if (!w.Ok)
        {
            r.Status = ScanStatus.Failed;
            Raise(r, w.ErrorCode == "ALIGNMENT" ? ExceptionType.AlignmentFailed : ExceptionType.UnreadableImage, w.Error ?? "The image could not be read.");
            return;
        }
        r.SheetPageNo = w.PageNo;
        var parts = (w.Qr ?? "").Split('|');
        if (parts.Length == 3 && parts[0] == "BMP1") { r.DetectedSheetNo = parts[1]; if (int.TryParse(parts[2], out var qp) && qp != w.PageNo) Raise(r, ExceptionType.SheetNotIdentified, $"The QR code says page {qp}, but the corner markers say page {w.PageNo}."); }
        // "?" stands for a digit that could not be read with certainty, "_" for an empty column.
        r.DetectedRoll = string.Concat(w.Roll!.Select(d => d.Class == "Answered" ? d.Options : d.Class == "Blank" ? "_" : "?"));
        r.DetectedSet = w.Set!.Class == "Answered" ? w.Set.Options : w.Set.Class == "Blank" ? null : "?";
        var min = dev.MinConfidence;
        r.Responses = w.Answers!.Select(a =>
        {
            var cls = Enum.Parse<ResponseClass>(a.Class);
            return new DetectedResponse { ScanResultId = r.Id, QuestionNo = a.No, DetectedClass = cls, DetectedOptions = a.Options, Confidence = (decimal)Math.Round(a.Confidence, 4), BubblesJson = AppJson.To(a.Bubbles), FinalClass = cls, FinalOptions = a.Options, NeedsReview = cls == ResponseClass.Ambiguous || (decimal)a.Confidence < min };
        }).ToList();
        if (redo is not null) db.Set<DetectedResponse>().AddRange(r.Responses);
        if (w.LowQuality) Raise(r, ExceptionType.LowQuality, "The scan is blurred, faint or missing a corner marker. Check the readings.");
        await IdentifyAsync(r, e, ct);
    }

    private void Raise(ScanResult r, ExceptionType t, string msg)
    {
        if (r.Exceptions.Any(x => x.Type == t && x.ResolvedAt is null)) return;
        var x = new ScanException { ScanResultId = r.Id, Type = t, Message = msg, CreatedAt = DateTime.UtcNow };
        r.Exceptions.Add(x);
        if (db.Entry(r).State is not (EntityState.Added or EntityState.Detached)) db.Set<ScanException>().Add(x);
    }
    private void Clear(ScanResult r, string how, params ExceptionType[] types)
    {
        foreach (var x in r.Exceptions.Where(x => x.ResolvedAt is null && types.Contains(x.Type))) { x.ResolvedAt = DateTime.UtcNow; x.ResolvedBy = me.UserId; x.Resolution = how; }
    }

    /// <summary>Works out the sheet, student and paper set. Anything uncertain raises an exception for a person to settle; nothing is guessed.</summary>
    private async Task IdentifyAsync(ScanResult r, Examination e, CancellationToken ct)
    {
        Clear(r, "Checked again", ExceptionType.SheetNotIdentified, ExceptionType.WrongExam, ExceptionType.UnknownRoll, ExceptionType.RollMismatch, ExceptionType.PaperSetUnknown, ExceptionType.PaperSetMismatch, ExceptionType.DuplicateSheet, ExceptionType.DuplicateStudent, ExceptionType.NotEligible);
        var sheet = r.DetectedSheetNo is null ? null : await db.Set<OmrSheet>().FirstOrDefaultAsync(s => s.SheetNo == r.DetectedSheetNo, ct);
        if (sheet is null)
        {
            r.OmrSheetId = null; r.IsActive = false;
            Raise(r, ExceptionType.SheetNotIdentified, r.DetectedSheetNo is null ? "The QR code could not be read. Type the Sheet ID printed at the bottom of the page." : $"Sheet {r.DetectedSheetNo} is not in the system.");
            r.Status = ScanStatus.NeedsReview; return;
        }
        if (sheet.ExaminationId != r.ExaminationId || sheet.Status == SheetStatus.Void)
        {
            r.OmrSheetId = null; r.IsActive = false; r.Status = ScanStatus.Failed;
            Raise(r, ExceptionType.WrongExam, sheet.Status == SheetStatus.Void ? $"Sheet {sheet.SheetNo} was voided." : "This sheet belongs to another examination.");
            return;
        }
        r.OmrSheetId = sheet.Id;
        var holder = await db.Set<ScanResult>().Where(x => x.OmrSheetId == sheet.Id && x.SheetPageNo == r.SheetPageNo && x.IsActive && x.Id != r.Id).Select(x => x.Id).FirstOrDefaultAsync(ct);
        if (holder != Guid.Empty)
        {
            r.IsActive = false; r.Status = ScanStatus.Duplicate;
            Raise(r, ExceptionType.DuplicateSheet, $"Sheet {sheet.SheetNo} page {r.SheetPageNo} was already scanned. The first scan is kept.");
            return;
        }
        r.IsActive = true;
        // Student
        var roll = r.DetectedRoll ?? "";
        var blankRoll = roll.All(c => c == '_');
        var readable = roll.Length > 0 && !roll.Contains('?') && !blankRoll && !roll.Trim('_').Contains('_');
        var value = roll.Trim('_');
        var manualRoll = r.Reviews.Any(v => v.Field == "ROLL" && v.Status is ReviewStatus.Applied or ReviewStatus.Approved);
        var match = readable ? await FindStudentAsync(e, value, ct) : null;
        if (sheet.StudentId is { } known)
        {
            r.StudentId = known;
            if (!manualRoll && readable && match?.Id != known) Raise(r, ExceptionType.RollMismatch, $"The bubbled roll number {value} does not match the student this sheet belongs to.");
            else if (!manualRoll && !sheet.IsPreprinted && roll.Contains('?')) Raise(r, ExceptionType.RollMismatch, $"The roll number ({roll}) is not clear on this page.");
        }
        else if (match is not null)
        {
            r.StudentId = match.Id; sheet.StudentId = match.Id;
        }
        else { r.StudentId = null; Raise(r, ExceptionType.UnknownRoll, readable ? $"No student in this academic year has roll number {value}." : $"The roll number is not clear ({(blankRoll ? "blank" : roll)})."); }
        if (r.StudentId is { } sid)
        {
            if (!await exams.Eligible(e).AnyAsync(s => s.Id == sid, ct) && !r.Exceptions.Any(x => x.Type == ExceptionType.NotEligible && x.Resolution == "Accepted")) Raise(r, ExceptionType.NotEligible, "This student is not on the list for this examination.");
            if (await db.Set<ScanResult>().AnyAsync(x => x.ExaminationId == r.ExaminationId && x.StudentId == sid && x.IsActive && x.OmrSheetId != sheet.Id && x.Id != r.Id, ct)) Raise(r, ExceptionType.DuplicateStudent, "Another sheet is already recorded for this student.");
        }
        // Paper set
        var sets = await db.Set<PaperSet>().Where(p => p.ExaminationId == e.Id && p.IsActive).ToListAsync(ct);
        var manualSet = r.Reviews.Any(v => v.Field == "SET" && v.Status is ReviewStatus.Applied or ReviewStatus.Approved);
        var read = r.DetectedSet is { Length: 1 } d && d != "?" ? d : null;
        if (sheet.PaperSetId is { } ps)
        {
            r.PaperSetId = ps;
            var code = sets.FirstOrDefault(s => s.Id == ps)?.SetCode;
            if (!manualSet && (r.DetectedSet == "?" || read is not null && read != code)) Raise(r, ExceptionType.PaperSetMismatch, $"The sheet is for set {code}, but the bubble reads {(read ?? "more than one set")}.");
        }
        else
        {
            var set = sets.FirstOrDefault(s => s.SetCode == read) ?? (sets.Count == 1 && r.DetectedSet is null ? sets[0] : null);
            r.PaperSetId = set?.Id;
            if (set is null) Raise(r, ExceptionType.PaperSetUnknown, read is null ? "The paper set bubble is not clear." : $"Set {read} does not exist for this examination.");
            else sheet.PaperSetId = set.Id;
        }
        if (sheet.Status is SheetStatus.Generated or SheetStatus.Printed) sheet.Status = SheetStatus.Scanned;
        await RefreshStatusAsync(r, ct);
        // The other page of the same sheet may have been waiting for the roll number or set found here.
        await db.SaveChangesAsync(ct);
        var waiting = await db.Set<ScanResult>().Include(x => x.Exceptions).Include(x => x.Reviews).Include(x => x.Responses).Where(x => x.OmrSheetId == sheet.Id && x.Id != r.Id && x.IsActive && (x.StudentId == null && r.StudentId != null || x.PaperSetId == null && r.PaperSetId != null)).ToListAsync(ct);
        foreach (var x in waiting) await IdentifyAsync(x, e, ct);
    }
    private async Task<Student?> FindStudentAsync(Examination e, string roll, CancellationToken ct)
    {
        var trimmed = roll.TrimStart('0');
        var list = await db.Set<Student>().Where(s => s.AcademicYearId == e.AcademicYearId && (s.RollNumber == roll || s.RollNumber == trimmed)).Take(2).ToListAsync(ct);
        return list.FirstOrDefault(s => s.RollNumber == roll) ?? (list.Count == 1 ? list[0] : null);
    }
    private async Task RefreshStatusAsync(ScanResult r, CancellationToken ct)
    {
        if (!r.IsActive) return;
        var sendMultiple = await settings.GetAsync("review.sendMultipleMarks", ct) == "true";
        var unclear = r.Responses.Count(x => x.NeedsReview);
        if (unclear > 0) Raise(r, ExceptionType.AmbiguousMarks, $"{unclear} question(s) need a person to check the mark."); else Clear(r, "All readings are settled", ExceptionType.AmbiguousMarks);
        if (sendMultiple && r.Responses.Any(x => x.FinalClass == ResponseClass.Multiple && !x.IsCorrected) && !r.Exceptions.Any(x => x.Type == ExceptionType.MultipleMarks)) Raise(r, ExceptionType.MultipleMarks, "At least one question has two or more marks.");
        var pending = r.Reviews.Any(v => v.Status == ReviewStatus.PendingApproval);
        r.Status = pending || r.Exceptions.Any(x => x.ResolvedAt is null) ? ScanStatus.NeedsReview : ScanStatus.Processed;
    }

    // ---------- results and review ----------
    private IQueryable<ResultRow> ResultRows() => db.Set<ScanResult>().AsNoTracking().Select(r => new ResultRow
    {
        Id = r.Id, Version = r.RowVersion, ExaminationId = r.ExaminationId, ExamCode = r.ScanBatch.Examination.Code, ScanBatchId = r.ScanBatchId, BatchNo = r.ScanBatch.BatchNo, FileName = r.ScanFile.OriginalName, FilePageNo = r.FilePageNo, SheetNo = r.OmrSheet == null ? r.DetectedSheetNo : r.OmrSheet.SheetNo, SheetPageNo = r.SheetPageNo,
        DetectedRoll = r.DetectedRoll, RollNumber = r.Student == null ? null : r.Student.RollNumber, StudentName = r.Student == null ? null : r.Student.FullName, SetCode = r.PaperSet == null ? null : r.PaperSet.SetCode, Confidence = r.Confidence, Status = r.Status, IsActive = r.IsActive,
        OpenExceptions = r.Exceptions.Count(x => x.ResolvedAt == null), PendingReviews = r.Reviews.Count(v => v.Status == ReviewStatus.PendingApproval), Problem = r.Exceptions.Where(x => x.ResolvedAt == null).OrderBy(x => x.CreatedAt).Select(x => x.Message).FirstOrDefault(), CreatedAt = r.CreatedAt,
    });
    private static readonly string[] ResultSearch = ["SheetNo", "RollNumber", "StudentName", "FileName", "DetectedRoll", "ExamCode"];
    public Task<PagedResult<ResultRow>> ResultsAsync(PageRequest r, CancellationToken ct) => ResultRows().PageAsync(r, ResultSearch, "-createdAt", ct);
    public async Task<byte[]> ResultsExportAsync(PageRequest r, CancellationToken ct) => ExcelRows.Export(excel, "Scanned sheets", await ResultRows().AllAsync(r, ResultSearch, "-createdAt", ct));

    private async Task<ScanResult> LoadAsync(Guid id, CancellationToken ct) => await db.Set<ScanResult>().AsSplitQuery().Include(r => r.Responses).Include(r => r.Exceptions).Include(r => r.Reviews).Include(r => r.OmrSheet).Include(r => r.PaperSet).Include(r => r.Student).GetAsync(id, ct);
    public async Task<ResultDetail> ResultAsync(Guid id, CancellationToken ct)
    {
        var row = await ResultRows().FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException("Scan");
        var r = await LoadAsync(id, ct);
        var e = await db.Set<Examination>().AsNoTracking().GetAsync(r.ExaminationId, ct);
        var queue = await db.Set<ScanResult>().Where(x => x.ExaminationId == r.ExaminationId && (x.Status == ScanStatus.NeedsReview || x.Id == id)).OrderBy(x => x.CreatedAt).Select(x => x.Id).ToListAsync(ct);
        var at = queue.IndexOf(id);
        return new()
        {
            Result = row, ExamName = e.Name, DetectedSheetNo = r.DetectedSheetNo, DetectedSet = r.DetectedSet, IsPreprinted = r.OmrSheet?.IsPreprinted ?? false, PixelsPerMm = r.PixelsPerMm, HasNormalized = r.NormalizedImagePath is not null, HasOriginal = r.OriginalImagePath is not null, ProcessingLog = r.ProcessingLog, QualityJson = r.QualityJson, Attempt = r.Attempt,
            Responses = r.Responses.OrderBy(x => x.QuestionNo).Select(x => new ResponseDto(x.QuestionNo, x.DetectedClass, x.DetectedOptions, x.Confidence, AppJson.From<List<WorkerBubble>>(x.BubblesJson), x.FinalClass, x.FinalOptions, x.NeedsReview, x.IsCorrected)).ToList(),
            Exceptions = r.Exceptions.OrderBy(x => x.ResolvedAt != null).ThenBy(x => x.CreatedAt).Select(x => new ExceptionDto(x.Id, x.Type, x.Message, x.CreatedAt, x.ResolvedAt, x.Resolution)).ToList(),
            Reviews = r.Reviews.OrderByDescending(v => v.At).Select(v => new ReviewDto(v.Id, v.Field, v.OldValue, v.NewValue, v.Reason, v.ReviewerName, v.At, v.Status, v.ApproverName, v.ApprovedAt)).ToList(),
            SetCodes = await db.Set<PaperSet>().Where(p => p.ExaminationId == e.Id && p.IsActive).OrderBy(p => p.SetCode).Select(p => p.SetCode).ToListAsync(ct),
            ActiveDuplicateId = r.Status == ScanStatus.Duplicate ? await db.Set<ScanResult>().Where(x => x.OmrSheetId == r.OmrSheetId && x.SheetPageNo == r.SheetPageNo && x.IsActive).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct) : null,
            CanReview = me.Has(Perms.ScanReview) && CanStillCorrect(e), NeedsApproval = await NeedsApprovalAsync(ct), PreviousId = at > 0 ? queue[at - 1] : null, NextId = at >= 0 && at < queue.Count - 1 ? queue[at + 1] : null,
        };
    }
    /// <summary>After results are verified, only an approver may change a reading, and it takes effect only after a new evaluation.</summary>
    private bool CanStillCorrect(Examination e) => e.Status is ExamStatus.Locked or ExamStatus.Scanning or ExamStatus.Evaluated || e.Status is ExamStatus.Verified or ExamStatus.Published && me.Has(Perms.ScanApprove);
    private async Task<bool> NeedsApprovalAsync(CancellationToken ct) => !me.Has(Perms.ScanApprove) && await settings.GetAsync("review.requireApproval", ct) == "true";
    private async Task<Examination> RequireCorrectableAsync(ScanResult r, CancellationToken ct)
    {
        var e = await db.Set<Examination>().GetAsync(r.ExaminationId, ct);
        if (!CanStillCorrect(e)) throw new BusinessException("The results are already verified. Ask the Science Head to make this change.");
        return e;
    }
    public async Task<string?> ImagePathAsync(Guid id, bool original, CancellationToken ct) => await db.Set<ScanResult>().Where(r => r.Id == id).Select(r => original ? r.OriginalImagePath : r.NormalizedImagePath).FirstOrDefaultAsync(ct);

    public async Task<ReviewStatus> CorrectAsync(Guid id, CorrectionInput i, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(i.Reason)) throw new FieldErrorException("reason", "Give a reason.");
        var r = await LoadAsync(id, ct);
        var e = await RequireCorrectableAsync(r, ct);
        if (r.Status is ScanStatus.Superseded or ScanStatus.Rejected or ScanStatus.Duplicate) throw new BusinessException("This scan is not in use.");
        var field = i.Field.Trim().ToUpperInvariant(); var value = i.Value.Trim().ToUpperInvariant();
        string? old;
        if (field.StartsWith('Q') && int.TryParse(field[1..], out var no))
        {
            var resp = r.Responses.FirstOrDefault(x => x.QuestionNo == no) ?? throw new FieldErrorException("field", "This page does not hold that question.");
            if (value.Any(c => c is < 'A' or > 'D') || value.Distinct().Count() != value.Length) throw new FieldErrorException("value", "Use the letters A to D, or leave it empty for blank.");
            value = new string(value.Order().ToArray()); old = resp.FinalOptions;
        }
        else if (field == "ROLL")
        {
            old = r.Student?.RollNumber ?? r.DetectedRoll;
            if (await FindStudentAsync(e, value, ct) is null) throw new FieldErrorException("value", "No student in this academic year has that roll number.");
        }
        else if (field == "SET")
        {
            old = r.PaperSet?.SetCode ?? r.DetectedSet;
            if (!await db.Set<PaperSet>().AnyAsync(p => p.ExaminationId == e.Id && p.IsActive && p.SetCode == value, ct)) throw new FieldErrorException("value", "That set does not exist for this examination.");
        }
        else if (field == "SHEET")
        {
            old = r.DetectedSheetNo;
            if (!await db.Set<OmrSheet>().AnyAsync(s => s.SheetNo == value && s.ExaminationId == e.Id, ct)) throw new FieldErrorException("value", "That Sheet ID does not belong to this examination.");
        }
        else throw new FieldErrorException("field", "Unknown field.");
        if (r.Reviews.Any(v => v.Field == field && v.Status == ReviewStatus.PendingApproval)) throw new BusinessException("A change to this field is already waiting for approval.");
        var pending = await NeedsApprovalAsync(ct);
        var rev = new ScanReview { ScanResultId = r.Id, Field = field, OldValue = old, NewValue = value, Reason = i.Reason.Trim(), ReviewerId = me.UserId!.Value, ReviewerName = me.FullName, At = DateTime.UtcNow, Status = pending ? ReviewStatus.PendingApproval : ReviewStatus.Applied };
        r.Reviews.Add(rev); db.Set<ScanReview>().Add(rev);
        if (pending) r.Status = ScanStatus.NeedsReview; else await ApplyAsync(r, e, rev, ct);
        await db.SaveChangesAsync(ct);
        return rev.Status;
    }

    private async Task ApplyAsync(ScanResult r, Examination e, ScanReview v, CancellationToken ct)
    {
        audit.Log("ScanCorrection", "ScanResult", r.Id, $"{v.Field}: '{v.OldValue}' → '{v.NewValue}' ({v.Reason})");
        if (v.Field[0] == 'Q' && int.TryParse(v.Field[1..], out var no))
        {
            var x = r.Responses.First(q => q.QuestionNo == no);
            x.FinalOptions = v.NewValue ?? ""; x.FinalClass = x.FinalOptions.Length switch { 0 => ResponseClass.Blank, 1 => ResponseClass.Answered, _ => ResponseClass.Multiple };
            x.NeedsReview = false; x.IsCorrected = x.FinalOptions != x.DetectedOptions || x.FinalClass != x.DetectedClass;
            await RefreshStatusAsync(r, ct);
            return;
        }
        if (v.Field == "SHEET") r.DetectedSheetNo = v.NewValue;
        if (v.Field == "ROLL")
        {
            var st = await FindStudentAsync(e, v.NewValue!, ct) ?? throw new BusinessException("The student no longer exists.");
            r.DetectedRoll = v.NewValue;
            if (r.OmrSheet is { } s) s.StudentId = st.Id;
            Clear(r, $"Roll number set to {v.NewValue}", ExceptionType.UnknownRoll, ExceptionType.RollMismatch);
        }
        if (v.Field == "SET")
        {
            var ps = await db.Set<PaperSet>().FirstAsync(p => p.ExaminationId == e.Id && p.IsActive && p.SetCode == v.NewValue, ct);
            r.DetectedSet = v.NewValue;
            if (r.OmrSheet is { } s) s.PaperSetId = ps.Id;
            Clear(r, $"Paper set set to {v.NewValue}", ExceptionType.PaperSetUnknown, ExceptionType.PaperSetMismatch);
        }
        await db.SaveChangesAsync(ct);
        await IdentifyAsync(r, e, ct);
    }

    public async Task DecideReviewAsync(Guid reviewId, bool approve, string? reason, CancellationToken ct)
    {
        var v = await db.Set<ScanReview>().GetAsync(reviewId, ct);
        if (v.Status != ReviewStatus.PendingApproval) throw new BusinessException("This change is not waiting for approval.");
        var r = await LoadAsync(v.ScanResultId, ct);
        var e = await RequireCorrectableAsync(r, ct);
        v.Status = approve ? ReviewStatus.Approved : ReviewStatus.Rejected; v.ApprovedBy = me.UserId; v.ApproverName = me.FullName; v.ApprovedAt = DateTime.UtcNow;
        if (approve) await ApplyAsync(r, e, v, ct);
        else { audit.Log("ScanCorrectionRejected", "ScanResult", r.Id, $"{v.Field}: {reason}"); await RefreshStatusAsync(r, ct); }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Accepts a warning that does not change any reading (for example, a faint but readable scan).</summary>
    public async Task AcceptExceptionAsync(Guid exceptionId, ResolveInput i, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(i.Reason)) throw new FieldErrorException("reason", "Give a reason.");
        var x0 = await db.Set<ScanException>().GetAsync(exceptionId, ct);
        var r = await LoadAsync(x0.ScanResultId, ct);
        await RequireCorrectableAsync(r, ct);
        var x = r.Exceptions.First(y => y.Id == exceptionId);
        if (x.Type is not (ExceptionType.LowQuality or ExceptionType.MultipleMarks or ExceptionType.NotEligible or ExceptionType.PaperSetMismatch or ExceptionType.RollMismatch)) throw new BusinessException("This problem must be fixed, not accepted.");
        if (x.Type is ExceptionType.NotEligible or ExceptionType.PaperSetMismatch or ExceptionType.RollMismatch && !me.Has(Perms.ScanApprove)) throw new ForbiddenException("Only the Science Head can accept this.");
        x.ResolvedAt = DateTime.UtcNow; x.ResolvedBy = me.UserId; x.Resolution = "Accepted";
        audit.Log("AcceptException", "ScanResult", r.Id, $"{x.Type} accepted: {i.Reason}");
        await RefreshStatusAsync(r, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Replaces the scan in use with this duplicate (for example, when the first scan was poor).</summary>
    public async Task UseInsteadAsync(Guid id, ResolveInput i, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(i.Reason)) throw new FieldErrorException("reason", "Give a reason.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var r = await LoadAsync(id, ct);
        var e = await RequireCorrectableAsync(r, ct);
        if (r.Status != ScanStatus.Duplicate) throw new BusinessException("Only a duplicate scan can replace another.");
        foreach (var o in await db.Set<ScanResult>().Where(x => x.OmrSheetId == r.OmrSheetId && x.SheetPageNo == r.SheetPageNo && x.IsActive).ToListAsync(ct)) { o.IsActive = false; o.Status = ScanStatus.Superseded; }
        await db.SaveChangesAsync(ct);
        audit.Log("ReplaceScan", "ScanResult", id, $"Scan replaced an earlier scan of sheet {r.DetectedSheetNo}: {i.Reason}");
        await IdentifyAsync(r, e, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
    public async Task RejectResultAsync(Guid id, ResolveInput i, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(i.Reason)) throw new FieldErrorException("reason", "Give a reason.");
        var r = await LoadAsync(id, ct);
        await RequireCorrectableAsync(r, ct);
        var wasActive = r.IsActive;
        r.IsActive = false; r.Status = ScanStatus.Rejected;
        foreach (var x in r.Exceptions.Where(x => x.ResolvedAt is null)) { x.ResolvedAt = DateTime.UtcNow; x.ResolvedBy = me.UserId; x.Resolution = "Scan rejected: " + i.Reason; }
        // A blank sheet got its student and set from this scan, so let the next scan decide again.
        if (wasActive && r.OmrSheet is { IsPreprinted: false } s && !await db.Set<ScanResult>().AnyAsync(x => x.OmrSheetId == s.Id && x.IsActive && x.Id != id, ct)) { s.StudentId = null; s.PaperSetId = null; s.Status = SheetStatus.Printed; }
        audit.Log("RejectScan", "ScanResult", id, $"Scan rejected: {i.Reason}");
        await db.SaveChangesAsync(ct);
    }
    public async Task ReprocessAsync(Guid id, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        await RequireCorrectableAsync(r, ct);
        if (r.Status is not (ScanStatus.Failed or ScanStatus.NeedsReview)) throw new BusinessException("Only failed sheets, or sheets waiting for review, can be processed again.");
        if (r.Reviews.Any(v => v.Status is ReviewStatus.Applied or ReviewStatus.Approved or ReviewStatus.PendingApproval)) throw new BusinessException("This sheet already has manual corrections. Reject it and scan it again instead.");
        var f = await db.Set<ScanFile>().Include(x => x.ScanBatch).ThenInclude(b => b.ScannerDevice).GetAsync(r.ScanFileId, ct);
        await ProcessPageAsync(f, await files.ReadAsync(f.StoragePath, ct), r.FilePageNo, r, ct);
        audit.Log("Reprocess", "ScanResult", id, $"Sheet processed again (attempt {r.Attempt})");
        await db.SaveChangesAsync(ct);
    }
}
