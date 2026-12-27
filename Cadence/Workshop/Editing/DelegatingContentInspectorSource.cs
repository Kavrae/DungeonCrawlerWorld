using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Text;
using Engine.Content;

namespace Workshop.Editing;

/// <summary>An inspector source answering every question as inner does, for a tab that changes a few answers of its own (a sprite's cell picker) over the game's source.</summary>
public abstract class DelegatingContentInspectorSource(IContentInspectorSource inner) : IContentInspectorSource
{
    public virtual IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => inner.ReferenceChoices(tableName);

    public virtual bool Offers(ContentInspectorPlace place, string choice) => inner.Offers(place, choice);

    public virtual string? ReferenceRefusal(ContentInspectorPlace place, Guid id) => inner.ReferenceRefusal(place, id);

    public virtual IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => inner.TextChoices(schema, field);

    public virtual string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => inner.NoteFor(schema, field, record);

    public virtual ContentInspectorDecoration? DecorationFor(ContentSchema schema) => inner.DecorationFor(schema);

    public virtual ContentInspectorChoice? ChoiceFor(ContentSchema schema) => inner.ChoiceFor(schema);

    public virtual IReadOnlyList<ContentField> FieldsInDisplayOrder(ContentSchema schema) => inner.FieldsInDisplayOrder(schema);

    public virtual bool StartsClosed(ContentSchema schema, ContentField field) => inner.StartsClosed(schema, field);

    public virtual bool IsFieldShown(ContentSchema schema, ContentField field, JsonElement json) => inner.IsFieldShown(schema, field, json);

    public virtual IReadOnlySet<string> UnreadKeys(EditableContentRecord record, ContentPath objectPath, ContentSchema schema, JsonElement json) => inner.UnreadKeys(record, objectPath, schema, json);

    public virtual string? GroupOf(ContentSchema schema, ContentField field) => inner.GroupOf(schema, field);

    public virtual string ElementTitle(ContentField field, int index, string? typeName) => inner.ElementTitle(field, index, typeName);

    public virtual string? TypeChangeConfirmation(ContentSchema schema, ContentField field) => inner.TypeChangeConfirmation(schema, field);

    public virtual JsonObject? MemberStart(ContentSchema schema, ContentField field, string memberName) => inner.MemberStart(schema, field, memberName);

    public virtual IReadOnlyList<ContentReferenceChoice> ReplacementChoices(string tableName, Guid recordId) => inner.ReplacementChoices(tableName, recordId);

    public virtual ContentInspectorNewOffer? NewRecordOffer(ContentSchema schema, ContentField field) => inner.NewRecordOffer(schema, field);

    public virtual int NewRecordOffersVersion => inner.NewRecordOffersVersion;

    public virtual FormattedText? SelectRecordOffer(ContentSchema schema, ContentField field) => inner.SelectRecordOffer(schema, field);

    public virtual IReadOnlyList<ContentInspectorPicker> PickersFor(ContentSchema schema, JsonElement json) => inner.PickersFor(schema, json);

    public virtual bool IsShownByPicker(ContentSchema schema, ContentField field) => inner.IsShownByPicker(schema, field);

    public virtual FormattedText? HintFor(ContentSchema schema, ContentField field) => inner.HintFor(schema, field);

    public virtual void FocusingField(ContentPath path) => inner.FocusingField(path);
}
