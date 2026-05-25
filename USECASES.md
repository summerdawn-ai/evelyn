# Evelyn Use Cases

This document collects concrete user-facing use cases and the product capabilities they depend on.

## Core use cases

| Use case | Required capabilities |
| --- | --- |
| "I have 10,000 LinkedIn contacts, figure out the 100 most important ones and where I know them from" | Contact strength (write); Contact interaction history (write) |
| "Where do I know this person from?" | Contact interaction history |
| "Remind me to contact my most important recruiters once a month" (or automatically from user's indicated goals) | Contact categorization; Contact strength; Contact interaction history |
| "I need a DJ for our wedding, who should I ask for contacts?" | Contact interests; Contact strength; Agentic interpretation / fuzzy search |
| "Who do I know who's into AI?" | Contact interests |
| "I just had lunch with Marco and we talked about xyz" | Contact interests (write); Contact interaction history (write) |
| "I'm gonna be in London next week, who could I have lunch with?" | Contact strength; Contact location |

## Federation use cases

| Use case | Required capabilities |
| --- | --- |
| "Does Nathan know any recruiters?" | Contact federation |
| "It says Nathan is connected to this person on LinkedIn - how?" | Contact federation; Browser extension |
| "What exactly does Nathan know about this person on LinkedIn?" | Query federation (Agent2Agent); Browser extension |
| "Who does Nathan know that's interested in AI and startups?" | Query federation (Agent2Agent) |

## Claw use cases

| Use case | Required capabilities |
| --- | --- |
| Execute all core use cases above | API access or Agent2Agent |
| "I see on his calendar that Bjorn has free time on Wednesday, let me check who he could have lunch with" | Calendar access; API access or Agent2Agent |
| "I see on his calendar that Bjorn had lunch with Marco, let me ask him what they talked about so I can update the history" | Calendar access; Agent2Agent |
