// A tiny behaviour tree: selectors try children in order, sequences run them in order, and the
// leaves are plain conditions and actions. Nothing is cached between ticks apart from what an
// action keeps itself, so calling Tick from the root every frame re-checks every guard.
using System;

public enum BtStatus
{
    Success,
    Failure,
    Running
}

public abstract class BtNode
{
    public abstract BtStatus Tick();
}

// Runs children left to right and stops at the first one that does not fail.
public sealed class BtSelector : BtNode
{
    private readonly BtNode[] children;

    public BtSelector(params BtNode[] children)
    {
        this.children = children;
    }

    public override BtStatus Tick()
    {
        foreach (BtNode child in children)
        {
            BtStatus status = child.Tick();

            if (status != BtStatus.Failure)
                return status;
        }

        return BtStatus.Failure;
    }
}

// Runs children left to right and stops at the first one that does not succeed.
public sealed class BtSequence : BtNode
{
    private readonly BtNode[] children;

    public BtSequence(params BtNode[] children)
    {
        this.children = children;
    }

    public override BtStatus Tick()
    {
        foreach (BtNode child in children)
        {
            BtStatus status = child.Tick();

            if (status != BtStatus.Success)
                return status;
        }

        return BtStatus.Success;
    }
}

// A guard: Success while the check passes, Failure when it does not.
public sealed class BtCondition : BtNode
{
    private readonly Func<bool> check;

    public BtCondition(Func<bool> check)
    {
        this.check = check;
    }

    public override BtStatus Tick()
    {
        return check() ? BtStatus.Success : BtStatus.Failure;
    }
}

// A leaf that does the work and reports whether it finished, is still going, or gave up.
public sealed class BtAction : BtNode
{
    private readonly Func<BtStatus> action;

    public BtAction(Func<BtStatus> action)
    {
        this.action = action;
    }

    public override BtStatus Tick()
    {
        return action();
    }
}
