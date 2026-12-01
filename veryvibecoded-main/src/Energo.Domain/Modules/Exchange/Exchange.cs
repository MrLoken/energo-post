using Energo.Domain.Common;
namespace Energo.Domain.Modules.Exchange;

public enum FileState { Quarantined, Ready, Rejected }
public sealed partial class StoredFile : AggregateRoot
{
    public Guid OwnerId { get; }
    public Guid BranchId { get; }
    public string Name { get; }
    public string MediaType { get; }
    public long Length { get; }
    public FileState State { get; private set; }
    public string? RejectionReason { get; private set; }
    public StoredFile(Guid id, Guid ownerId, Guid branchId, string name, string mediaType, long length) : base(id)
    {
        OwnerId = Rules.Id(ownerId); BranchId = Rules.Id(branchId); Name = Rules.Text(name, 255);
        Rules.Require(!name.Contains('/') && !name.Contains('\\') && !name.Any(char.IsControl), "invalidFileName", "File name must not contain paths or control characters.");
        Rules.Require(mediaType is "image/jpeg" or "image/png" or "application/pdf" or "text/csv" or "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "unsupportedMediaType", "File type is not allowed.");
        Rules.Require(length is > 0 and <= 26214400, "fileTooLarge", "File must contain 1..25 MiB."); MediaType = mediaType; Length = length;
    }
    public void CompleteInspection(bool contentMatchesType, bool malwareCheckPassed, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(State == FileState.Quarantined, "invalidState", "File has already been inspected.");
        State = contentMatchesType && malwareCheckPassed ? FileState.Ready : FileState.Rejected;
        RejectionReason = State == FileState.Rejected ? context.Reason : null; Changed("fileInspected", context);
    }
    public void RequireUsable() => Rules.Require(State == FileState.Ready && !Archived, "fileNotReady", "File must pass inspection before attachment or download.");
    public void Retire(bool hasReferences, ChangeContext context)
    { EnsureChange(context); Rules.Require(!hasReferences, "fileInUse", "Attached historical files cannot be removed."); Archive(context); }
}
public enum JobState { Queued, Running, Succeeded, Failed, Cancelled }
public sealed partial class BackgroundJob : AggregateRoot
{
    public Guid SubjectId { get; }
    public JobState State { get; private set; }
    public int Progress { get; private set; }
    public bool CanCancel { get; }
    public Guid? ResultId { get; private set; }
    public string? ErrorCode { get; private set; }
    public BackgroundJob(Guid id, Guid subjectId, bool canCancel) : base(id) { SubjectId = Rules.Id(subjectId); CanCancel = canCancel; }
    public void Start(ChangeContext context)
    { EnsureChange(context); Rules.Require(State == JobState.Queued, "invalidState", "Only queued jobs can start."); State = JobState.Running; Changed("jobStarted", context); }
    public void ReportProgress(int progress, ChangeContext context)
    { EnsureChange(context); Rules.Require(State == JobState.Running && progress >= Progress && progress < 100, "invalidProgress", "Progress must be monotonic; 100 means success."); Progress = progress; Changed("jobProgress", context); }
    public void Succeed(Guid? resultId, ChangeContext context)
    { EnsureChange(context); Rules.Require(State == JobState.Running, "invalidState", "Only running jobs can succeed."); var result = resultId is { } r ? Rules.Id(r) : (Guid?)null; State = JobState.Succeeded; Progress = 100; ResultId = result; Changed("jobSucceeded", context); }
    public void Fail(string errorCode, ChangeContext context)
    { EnsureChange(context); Rules.Require(State == JobState.Running, "invalidState", "Only running jobs can fail."); ErrorCode = Rules.Text(errorCode); State = JobState.Failed; Changed("jobFailed", context); }
    public void Cancel(ChangeContext context)
    { EnsureChange(context); Rules.Require(CanCancel && State is JobState.Queued or JobState.Running, "jobNotCancellable", "Job cannot be cancelled."); State = JobState.Cancelled; Changed("jobCancelled", context); }
}
public enum ImportState { Uploaded, Mapped, Previewed, Committed }
public enum ImportMode { Atomic, ValidRowsOnly }
public sealed record ImportRow(int Number, bool Valid, string? ErrorCode);
public sealed partial class ImportBatch : AggregateRoot
{
    public Guid FileId { get; }
    public ImportState State { get; private set; }
    public long? PreviewInputVersion { get; private set; }
    public Guid? PreviewId { get; private set; }
    public IReadOnlyList<ImportRow> Rows { get; private set; } = [];
    public IReadOnlyList<int> CommittedRows { get; private set; } = [];
    public ImportBatch(Guid id, Guid fileId) : base(id) { FileId = Rules.Id(fileId); }
    public void Map(ChangeContext context)
    { EnsureChange(context); Rules.Require(State != ImportState.Committed, "alreadyCommitted", "Committed import is immutable."); State = ImportState.Mapped; PreviewId = null; PreviewInputVersion = null; Rows = []; Changed("importMapped", context); }
    public void Preview(Guid previewId, long inputVersion, IEnumerable<ImportRow> rows, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(State is ImportState.Mapped or ImportState.Previewed, "invalidState", "Map columns before preview.");
        Rules.Id(previewId); Rules.Require(inputVersion > 0, "invalidVersion", "Preview version must be positive."); var candidate = Rules.Snapshot(rows);
        Rules.Require(candidate.Count > 0 && candidate.All(r => r.Number > 0 && (r.Valid || !string.IsNullOrWhiteSpace(r.ErrorCode))) && candidate.Select(r => r.Number).Distinct().Count() == candidate.Count, "invalidImportRows", "Rows require unique numbers and errors for invalid data.");
        PreviewId = previewId; PreviewInputVersion = inputVersion; Rows = candidate; State = ImportState.Previewed; Changed("importPreviewed", context);
    }
    public void Commit(Guid previewId, long currentInputVersion, ImportMode mode, ChangeContext context)
    {
        EnsureChange(context); Rules.EnumValue(mode); Rules.Require(State == ImportState.Previewed && PreviewId == previewId && PreviewInputVersion == currentInputVersion, "staleImportPreview", "Preview is stale; validate again.");
        Rules.Require(mode != ImportMode.Atomic || Rows.All(r => r.Valid), "invalidImportRows", "Atomic import cannot contain invalid rows.");
        Rules.Require(Rows.Any(r => r.Valid), "emptyImport", "No valid rows to commit.");
        CommittedRows = Rules.Snapshot(Rows.Where(r => r.Valid).Select(r => r.Number)); State = ImportState.Committed; Changed("importCommitted", context);
    }
}
