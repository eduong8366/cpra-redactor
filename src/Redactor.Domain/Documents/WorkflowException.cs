namespace Redactor.Domain.Documents;

/// <summary>A workflow step that the document's state does not allow. The message is written for the user.</summary>
public sealed class WorkflowException : Exception
{
    public WorkflowException()
    {
    }

    public WorkflowException(string message)
        : base(message)
    {
    }

    public WorkflowException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
