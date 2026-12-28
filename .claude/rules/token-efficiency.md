# Token Efficiency

Always aim for the most effective implementation that uses the fewest tokens. Never cut correctness, security checks, tests or acceptance criteria to save tokens.

## Context and reading
- Read only what the task needs. Use targeted `grep`/`sed -n` ranges or file offsets rather than whole files or directories.
- Don't re-read a file you just wrote or edited, or one whose content is already in context.
- Reuse facts, decisions and search results already established in the conversation or `_memory/` instead of re-deriving them.
- Pipe noisy commands through `tail`, `grep` or `head`, or hand them to the `terminal` agent so only the needed result comes back.

## Delegation
- Do small, known-target work (a handful of tool calls) inline. Don't spawn an agent for it.
- Spawn subagents only for genuinely independent or large work, and run independent ones in parallel in a single message.
- Give each subagent a narrow objective, an explicit write fence, only the files it must read, and a hard report-size cap (≤ 2 KB by default).
- Use the cheapest tier that fits (see `.claude/skills/agent-kit-models.map.md`): `fast` for commands, `light` for implementation and tests, `frontier` only for evaluation, diagnosis and arbitration.
- Resume an existing agent with a delta prompt (`SendMessage`) when the protocol allows, instead of a fresh spawn that re-reads everything.
- Don't run the same check twice: once a worker or evaluator has reported a verified result, don't repeat it unless the tree has changed since.

## Output
- Keep replies, PR bodies and reports concise: state results, not narration.
- Make the smallest diff that fully solves the task. Don't refactor or reformat unrelated code.
- Prefer deterministic scripts, focused tests and diffs over long explanations.
