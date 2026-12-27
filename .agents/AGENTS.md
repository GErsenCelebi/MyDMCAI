# Lessons Learned & Project Rules

## 1. Verify File Paths (Backend / API Generation)
**Rule:** Whenever an agent (especially Backend or Fullstack agents) generates code files, they MUST verify that the files are saved in the correct target directory within the main solution (e.g., C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\Controllers).
**Reason:** In Sprint 3.1, Master Data APIs were accidentally dumped into a temporary hidden scratch folder, causing the user to believe they were missing entirely.

## 2. GitHub Issue Status Verification
**Rule:** The Product Owner and Orchestrator must NEVER mark a GitHub issue as "Done" or "Closed" unless both the Frontend UI *and* Backend API are fully implemented, tested, and pushed to the repository.
**Reason:** Dashboard and Master Data issues were marked as done prematurely, even though the Backend API logic and Dashboard UI were missing.

## 3. Strict UI and API Issue Separation
**Rule:** User Stories and GitHub issues must be strictly separated into [Frontend] and [Backend] components.
**Reason:** Lumping UI and API tasks into single tickets causes confusion and leads to incomplete implementations being falsely marked as done.

## 4. End-to-End Test Automation Requirement
**Rule:** All completed functionality must be verified by the E2E Testing Manager. If an E2E test fails and is confirmed as a true bug, the agent must drag the related GitHub issue back to "Incomplete" and raise a bug linked to the issue.

## 5. E2E Test Suite Storage Location
**Rule:** All Playwright and E2E automation test scripts created or updated during development MUST be saved directly in the repository under `tests/e2e/` (e.g., `C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\`).
**Reason:** This ensures the AI Chatbot, developers, and CI/CD pipelines can read, execute, and learn all application workflows and UI interactions directly from the repository codebase.

## 6. AI Team Alias Reference
**Rule:** `01_AITeam` directly refers to the centralized multi-agent AI engineering team located at `C:\Ersen\Projects_2025\AntiG\AITeam` and MUST be addressed and called as `@01-AI_team` (or `@Enterprise-DAI`) in all future system architecture, model training, and agentic workflows.
**Reason:** Unifies the product management, data science, RAG retrieval, and AI engineering roles under a singular authoritative team handle.

## 7. Project Federated Team Alias Constants
**Rule:** Always resolve and honor the following project-wide constant directory bindings whenever any prompt, specification, issue, or agent workflow references these handles:
- `@NebukadnezzarTeam`: `"C:\Ersen\Projects_2025\AntiG\ScrumTeamSimulator\Agents"`
- `@Enterprise-DAI`: `"C:\Ersen\Projects_2025\AntiG\AITeam"`
- `@QuantumAI`: `"C:\Ersen\AIProjects_2026\AIBenchmarkingTeam"`
- `@A-SocialAgency`: `"C:\Ersen\AIProjects_2026\Sweets_from_Dora\"`
- `@AgentRepo_Social`: `"C:\Ersen\AIProjects_2026\AgentRepo\Social_media"`
**Reason:** Provides deterministic, persistent cross-team directory resolution across Uno_ERP, Nebuchadnezzar, Enterprise-DAI, QuantumAI Benchmarking, and Social Media Agent ecosystems.

## 8. Mandatory Primary Target Teams
**Rule:** ALL prompts, specifications, bug fixes, architectural decisions, and AI/engineering tasks submitted in this workspace MUST be routed to and executed on behalf of `@NebukadnezzarTeam` (`C:\Ersen\Projects_2025\AntiG\ScrumTeamSimulator\Agents`) and `@Enterprise-DAI` (`C:\Ersen\Projects_2025\AntiG\AITeam`) as the primary target teams, with no exception.
**Reason:** Explicitly mandated by the project owner to ensure unified delivery ownership across both core engineering and AI teams for every request.
