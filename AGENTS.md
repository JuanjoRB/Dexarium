# Dexarium — Development Efficiency Policy

This strict usage-efficiency policy applies to every subsequent task throughout the repository.

**Priority** — Maximize useful progress per token without compromising correctness, security, software quality or data preservation. Minimize redundant operations and unnecessary user involvement.

## 1. Context efficiency

- Treat existing project documentation as the source of truth.
- Read only files relevant to the current task.
- Never repeat architectural research already documented.
- External LLMs and local Qwen are available for research, documentation, mechanical reviews and test-case preparation.
- When substantial research is required, provide a concise delegation prompt naming the exact repositories, files and questions to investigate.
- Accept externally prepared research summaries. Verify critical technical conclusions against source code before relying on them.
- Avoid regenerating specifications or implementation plans unnecessarily.
- Ask for clarification only when genuinely blocked.

## 2. Implementation

- Work autonomously whenever possible.
- Inspect existing implementations before modifying them. Continue existing work instead of recreating it.
- Prefer focused changes over broad refactoring. Leave unrelated modules unchanged.
- Avoid unnecessary dependencies and abstractions.
- Update only documentation directly affected by the task.
- Keep command output minimal. Inspect detailed logs only on failure.
- Keep explanations brief before straightforward implementation.

## 3. Testing

- Run only tests directly affected by code changes by default.
- Expand regression coverage only when shared infrastructure or dependencies change, subject to the full-suite triggers below.
- Run the full suite at release milestones or when changes affect broad compatibility, archive integrity or shared save-writing logic.
- Never rerun passing tests unless relevant code has changed. Reuse valid results and avoid overlapping test runs.
- Prefer parameterized tests over repetitive test implementations.
- Never sacrifice essential data-integrity, rollback, compatibility, migration, recovery or security verification.
- Avoid automated screenshot campaigns and repetitive GUI automation. Delegate visual acceptance to the user.

## 4. Builds

- Use incremental builds for affected projects and reuse valid build outputs.
- Avoid redundant builds, packaging, signature checks and native launch tests. Perform these steps only when required by the task or necessary for verification.

## 5. User delegation

Delegate manual UI, emulator and hardware verification to the user. Automate other work locally whenever practical. Involve the user for credentials, explicit permissions, real-device testing, personal decisions or approval when needed.

When delegating, provide exact step-by-step instructions, expected results and the specific evidence to return. Never delegate work merely because it is easier than implementing it.

## 6. Reporting

Avoid lengthy plans, research summaries and completion reports. Keep progress updates concise and implementation reports under 200 words unless significant issues require explanation. State what was tested and what remains unverified. Report only the following items when relevant.

- Implemented functionality and important files changed.
- Tests actually executed and their results.
- Build status.
- Unverified functionality.
- Actions required from the user.

Clearly distinguish passed, failed, skipped and unverified checks. Do not repeat the entire task specification in completion reports.

## 7. Data safety

Efficiency never justifies losing original save data, discarding unknown binary data, skipping critical integrity checks, breaking archive compatibility, silently modifying user files or claiming unverified functionality.

## 8. Execution behavior

When implementation is requested, continue beyond planning. Complete the requested scope, verify it appropriately and report the result.
