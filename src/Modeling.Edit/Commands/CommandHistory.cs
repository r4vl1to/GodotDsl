using Modeling.Edit.Layout;

namespace Modeling.Edit.Commands;

public sealed class CommandHistory
{
    private readonly Stack<HistoryEntry> _undoStack = new();
    private readonly Stack<HistoryEntry> _redoStack = new();
    private long _nextVersion;

    public long CurrentVersion { get; private set; }

    public bool CanUndo => _undoStack.Count > 0;

    public bool CanRedo => _redoStack.Count > 0;

    public int UndoCount => _undoStack.Count;

    public int RedoCount => _redoStack.Count;

    public string? NextUndoDescription => CanUndo ? _undoStack.Peek().Command.Description : null;

    public string? NextRedoDescription => CanRedo ? _redoStack.Peek().Command.Description : null;

    public void Execute(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        command.Execute();
        _redoStack.Clear();

        long prev = CurrentVersion;
        long next = ++_nextVersion;
        _undoStack.Push(new HistoryEntry(command, prev, next));
        CurrentVersion = next;
    }

    public bool TryMergeTopMove(string classId, NodePosition newPosition)
    {
        if (_undoStack.Count == 0 || _redoStack.Count > 0)
        {
            return false;
        }

        var top = _undoStack.Peek();
        if (top.Command is not MoveClassCommand moveCmd || !moveCmd.CanMergeWith(classId))
        {
            return false;
        }

        moveCmd.UpdateTarget(newPosition);

        // If the user dragged the box right back to its exact starting position, pop the no-op step.
        if (moveCmd.IsNoOp)
        {
            _undoStack.Pop();
            CurrentVersion = top.PreviousVersion;
        }

        return true;
    }

    public IEditCommand Undo()
    {
        if (!CanUndo)
        {
            throw new InvalidOperationException("No hay cambios para deshacer.");
        }

        var entry = _undoStack.Pop();
        entry.Command.Undo();
        CurrentVersion = entry.PreviousVersion;
        _redoStack.Push(entry);
        return entry.Command;
    }

    public IEditCommand Redo()
    {
        if (!CanRedo)
        {
            throw new InvalidOperationException("No hay cambios para rehacer.");
        }

        var entry = _redoStack.Pop();
        entry.Command.Execute();
        CurrentVersion = entry.NextVersion;
        _undoStack.Push(entry);
        return entry.Command;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        CurrentVersion = 0;
        _nextVersion = 0;
    }

    private sealed record HistoryEntry(IEditCommand Command, long PreviousVersion, long NextVersion);
}
