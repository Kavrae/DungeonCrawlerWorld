namespace Engine.Content;

/// <summary>Something outside the module list that owns content types: a host's presentation tables, which no module declares because no module reads them.</summary>
/// <remarks>Declares exactly as a module's DeclareContentTypes does, under Name: the owner and version a table its codecs write records in its header.</remarks>
public interface IContentTypeOwner
{
    string Name { get; }

    void DeclareContentTypes(ContentTypeDeclarations contentTypes);
}
