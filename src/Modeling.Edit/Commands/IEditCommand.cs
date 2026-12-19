namespace Modeling.Edit.Commands;

public interface IEditCommand
{
    string Description { get; }

    void Execute();

    void Undo();
}
