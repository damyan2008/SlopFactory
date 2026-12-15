namespace Meth.Models
{
    /// <summary>Persisted full-test lifecycle states. Finalized attempts cannot be reopened.</summary>
    public enum AttemptState
    {
        Active,
        Finalized
    }
}
