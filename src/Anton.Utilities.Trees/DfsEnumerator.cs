using System.Collections;
using System.Diagnostics;

namespace Anton.Utilities.Trees;

public enum DfsAction
{
    Recurse,
    PreventRecursionOnce,
    KeepPreventingRecursion,
}

public enum DfsVisitationState
{
    BeforeProcess,
    Process,
    BeforeChildren,
    ProcessChild,
    AfterChildren,
    AfterProcess,
}

/// <summary>Lets the code that enumerates a tree decide where to go next.</summary>
public interface IDfsController
{
    DfsAction Action { get; set; }
}

public sealed class DfsEnumerator<TNode> : IDfsController, IEnumerator<DfsEnumerationContext<TNode>>
    where TNode : class, INode<TNode>
{
    private readonly EnumerationContextCollection<TNode> _contexts;
    private readonly Stack<StackFrame> _stack = new();

    internal DfsEnumerator(TNode root, EnumerationContextCollection<TNode> contexts)
    {
        _contexts = contexts;
        _stack.Push(new()
        {
            Node = root,
            State = DfsVisitationState.BeforeProcess,
        });
    }

    private readonly record struct StackFrame
    {
        public required TNode Node { get; init; }
        public required DfsVisitationState State { get; init; }
        public int ChildIndex { get; init; }
    }

    public DfsAction Action { get; set; } = DfsAction.Recurse;

    /// <summary>Has no value before the first <see cref="MoveNext"/>.</summary>
    public DfsEnumerationContext<TNode> Current { get; private set; }

    object IEnumerator.Current => Current;

    private void SetCurrent(in StackFrame frame)
    {
        Current = new(
            node: frame.Node,
            state: frame.State,
            controller: this,
            contexts: _contexts);
        _contexts.Update(Current);
    }

    private bool TryConsumePreventRecursion()
    {
        if (Action == DfsAction.Recurse)
        {
            return false;
        }

        if (Action == DfsAction.PreventRecursionOnce)
        {
            Action = DfsAction.Recurse;
        }
        return true;
    }

    /// <summary>
    /// Forgets the action when nothing is left below the node that it was for. It would leave out
    /// the nodes next to it instead.
    /// </summary>
    private void EndPreventRecursionOnce()
    {
        if (Action == DfsAction.PreventRecursionOnce)
        {
            Action = DfsAction.Recurse;
        }
    }

    public bool MoveNext()
    {
        if (Current.State == DfsVisitationState.AfterProcess)
        {
            EndPreventRecursionOnce();
        }

        while (true)
        {
            if (_stack.Count == 0)
            {
                return false;
            }
            var frame = _stack.Pop();

            switch (frame.State)
            {
                case DfsVisitationState.Process:
                case DfsVisitationState.ProcessChild:
                    {
                        if (TryConsumePreventRecursion())
                        {
                            continue;
                        }
                        break;
                    }
                case DfsVisitationState.AfterChildren:
                case DfsVisitationState.AfterProcess:
                    {
                        EndPreventRecursionOnce();
                        break;
                    }
            }

            SetCurrent(frame);

            switch (frame.State)
            {
                case DfsVisitationState.BeforeProcess:
                    {
                        _stack.Push(frame with
                        {
                            State = DfsVisitationState.Process,
                        });
                        return true;
                    }
                case DfsVisitationState.Process:
                    {
                        _stack.Push(frame with
                        {
                            State = DfsVisitationState.AfterProcess,
                        });

                        if (frame.Node.ChildNodes.Count > 0)
                        {
                            _stack.Push(frame with
                            {
                                State = DfsVisitationState.BeforeChildren,
                            });
                        }
                        return true;
                    }
                case DfsVisitationState.BeforeChildren:
                    {
                        _stack.Push(frame with
                        {
                            State = DfsVisitationState.AfterChildren,
                        });

                        if (frame.Node.ChildNodes.Count > 0)
                        {
                            _stack.Push(frame with
                            {
                                ChildIndex = 0,
                                State = DfsVisitationState.ProcessChild,
                            });
                        }
                        return true;
                    }
                case DfsVisitationState.ProcessChild:
                    {
                        var nextChildIndex = frame.ChildIndex + 1;
                        var childLayers = frame.Node.ChildNodes;
                        if (nextChildIndex < childLayers.Count)
                        {
                            _stack.Push(frame with
                            {
                                ChildIndex = nextChildIndex,
                            });
                        }

                        var child = childLayers[frame.ChildIndex];
                        _stack.Push(new()
                        {
                            Node = child,
                            State = DfsVisitationState.BeforeProcess,
                        });
                        continue;
                    }
                case DfsVisitationState.AfterChildren:
                case DfsVisitationState.AfterProcess:
                    {
                        return true;
                    }

                default:
                    {
                        throw new UnreachableException();
                    }
            }
        }
    }

    public void Dispose() => _contexts.Dispose();

    public void Reset() => throw new NotSupportedException();
}
