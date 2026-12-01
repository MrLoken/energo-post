using System.Collections.ObjectModel;
using Energo.Domain.Common;
namespace Energo.Domain.Modules.Exchange;

public sealed record RecognizedField(string Value, decimal Confidence);
public sealed partial class RecognitionDraft : AggregateRoot
{
    public Guid FileId { get; }
    public IReadOnlyDictionary<string, RecognizedField> Fields { get; }
    public IReadOnlyDictionary<string, string>? ConfirmedValues { get; private set; }
    public Guid? ConfirmedBy { get; private set; }
    public RecognitionDraft(Guid id, Guid fileId, IReadOnlyDictionary<string, RecognizedField> fields) : base(id)
    {
        FileId = Rules.Id(fileId); Rules.Require(fields.Count > 0, "emptyRecognition", "Recognition needs candidate fields.");
        foreach (var field in fields) { Rules.Text(field.Key, 100); Rules.Fraction(field.Value.Confidence); }
        Fields = new ReadOnlyDictionary<string, RecognizedField>(fields.ToDictionary());
    }
    public void Confirm(IReadOnlyDictionary<string, string> reviewedValues, ChangeContext context)
    {
        EnsureChange(context); Rules.Require(ConfirmedBy is null, "alreadyConfirmed", "Recognition has already been reviewed.");
        Rules.Require(Fields.Keys.Order().SequenceEqual(reviewedValues.Keys.Order()), "incompleteReview", "Review each recognized field explicitly.");
        ConfirmedValues = new ReadOnlyDictionary<string, string>(reviewedValues.ToDictionary(x => x.Key, x => Rules.Text(x.Value, 4000)));
        ConfirmedBy = context.ActorId; Changed("recognitionConfirmed", context);
    }
}
