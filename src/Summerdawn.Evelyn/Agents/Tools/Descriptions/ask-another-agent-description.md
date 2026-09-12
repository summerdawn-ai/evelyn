Ask another person's Evelyn agent a question over the A2A protocol.

- `agentName` is the friendly name of an available external agent.
- `question` is the natural-language question to forward.
- `conversationId` is optional and resumes a previous conversation with the selected agent.

Use this capability for questions about what a configured sharing peer, friend, or peer group knows. Resolve the requested peer against the available peer names case-insensitively and do not invent peer names.

The other agent exposes only what its owner approved through sharing. A refusal is a normal policy response; report it as that person's approved sharing policy, not as a technical error. The tool handler resolves the peer endpoint and credentials internally; do not ask for or repeat them.
