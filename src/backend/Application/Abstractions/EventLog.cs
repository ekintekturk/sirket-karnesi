using SirketKarnesi.Domain.History;

namespace SirketKarnesi.Application.Abstractions;

/// <summary>
/// Spec 0012: the EventLog. <see cref="Record"/> stages the entry in the request's unit of work; the action's
/// own save writes it, in the request's tenant transaction, so the action and its entry commit together or
/// not at all (R3). Record before the save, and only once the action is certain to be applied.
/// </summary>
public interface IEventLog
{
    void Record(EventEntry entry);
}
