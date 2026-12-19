namespace Modeling.Edit.Commands;

/// <summary>
/// Executes a sequence of edit commands as a single atomic Undo/Redo step.
/// </summary>
public sealed class CompoundEditCommand : IEditCommand
{
    private readonly IReadOnlyList<IEditCommand> _commands;

    public CompoundEditCommand(string description, IReadOnlyList<IEditCommand> commands)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(commands);

        Description = description;
        _commands = commands;
    }

    public string Description { get; }

    public IReadOnlyList<IEditCommand> Commands => _commands;

    public void Execute()
    {
        for (int i = 0; i < _commands.Count; i++)
        {
            _commands[i].Execute();
        }
    }

    public void Undo()
    {
        for (int i = _commands.Count - 1; i >= 0; i--)
        {
            _commands[i].Undo();
        }
    }
}
