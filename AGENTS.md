# Repository instructions

Before responding to any task in this repository, read and follow
[the development workflow](.docs/development-workflow.md). It applies to features,
bug fixes, refactors, tests, documentation, and repository configuration changes.
For questions and read-only investigations, read the workflow but do not create a
branch unless changes are needed.

For implementation tasks, create a short-lived `codex/<descriptive-name>` branch
before editing. Continue the existing task branch for follow-ups to the same work.
Never implement directly on `main`. Preserve unrelated user work.

Put all project documentation in `.docs/`, including user guides, design documents,
plans, research notes, and technical explanations. The root `README.md`, `AGENTS.md`,
and third-party license/notice files are exceptions; existing third-party materials
may also remain in `LICENSES/`. Any other documentation file in the repository root
requires explicit user approval before creating or moving it there. When moving
documentation, update relative links and the documented repository structure.

Follow the workflow's validation steps. Keep work local unless the user explicitly
asks to push to GitHub or publish a pull request; do not automatically push task
branches. Do not merge a pull request or push directly to `main` without an explicit user instruction. A newer,
explicit user instruction takes precedence over these repository defaults.

## Standing commit and documentation rules

For every requested change, validate and review the work, then commit the task's
changes before reporting completion; no separate commit request is needed. Use
focused, descriptive commits for each completed task, and separate independently
meaningful changes in larger tasks. Include related documentation in the same
commit. Stage only this task's files or hunks and preserve unrelated work. Follow
this repository's branch workflow. Commit locally; pushing or merging requires
the user's instruction. If committing is blocked, explain why and what remains.
Read-only tasks do not require a commit.

Assess documentation impact on every change. Update affected README sections,
usage guides, setup/configuration instructions, and implementation/status notes.
Add documentation for new features or workflows that lack it. Write practical
steps for a user who does not code: where to find the feature, how to use it, and
what to expect. Keep links and examples accurate and follow this repository's
documentation location conventions. If no documentation update is needed, explain
why in the completion report.

The completion report must describe what changed and how to use it, documentation
updated (or why none was needed), validation results, commit hash(es), branch,
and any remaining limitations. The shared policy is maintained at
`D:/Drake/git-projects/AGENTS.md`; read it when available. This section remains
applicable in separate checkouts and worktrees where that file is unavailable.
