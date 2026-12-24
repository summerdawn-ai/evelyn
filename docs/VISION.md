# Product Vision

This document describes the product vision for Evelyn.

## Overview

Evelyn is an ambient, agent-native relationship intelligence layer that helps people maintain continuity across personal and professional networks without turning relationships into a CRM pipeline. It passively aggregates context from sources such as LinkedIn, email, calendars, contacts, and messaging platforms, then structures that information into an enriched relationship graph and searchable interaction history.

The goal is to reduce relational entropy: helping people remember where they know someone from, maintain weak ties over time, and increase opportunities for serendipity, collaboration, introductions, and luck.

Evelyn is aimed at people who want to improve their networking and relationship continuity without needing to actively maintain a CRM system or live inside another application. Rather than requiring manual contact management, it quietly builds relational context in the background while remaining accessible through natural interaction with agents and assistants. Users can also enrich or correct information with minimal friction through conversational interactions.

## Core Capabilities

1. **Passive relationship enrichment.** Automatically aggregates and enriches relationship context from LinkedIn, email, calendars, contacts, messaging platforms, and lightweight annotations. Evelyn continuously builds contextual memory and relationship understanding without requiring explicit CRM maintenance.
2. **Structured interaction history.** Conversations, meetings, chats, introductions, and other interactions are transformed into searchable relational memory over time. Instead of communication remaining trapped inside disconnected tools, Evelyn builds a longitudinal interaction history that helps users recall who they spoke with, what they discussed, and how relationships evolved.
3. **Privacy-focused and user-owned.** Sensitive interaction data remains under user control rather than locking data into another SaaS platform, while federation capabilities allow users to selectively expose relationship metadata to trusted peers. Evelyn is designed around privacy boundaries between raw data, confidential enrichment, shareable relationship metadata, and public information.
4. **Ambient integration and agent-native access.** Evelyn exposes relationship intelligence through conversational interfaces and open protocols such as REST, A2A, and MCP. Built-in and external agents can query and update Evelyn's relationship context from the tools where users already work, while Evelyn remains focused on its own data rather than operating those surrounding systems.
5. **Low-friction conversational interaction.** Users can actively enrich, query, and interact with their relationship graph through natural language rather than forms or manual CRM workflows. Casual conversational updates such as "I had coffee with Marco" or "Who do I know in London interested in AI?" become first-class interactions with Evelyn.
6. **Proactive continuity and serendipity support.** Evelyn gently nudges users about dormant but valuable relationships, potential introductions, or people relevant to current goals, helping reduce accidental disconnection without turning networking into a sales workflow.
7. **Trusted-circle network augmentation.** Users can optionally share selected relationship metadata with trusted friends in order to make extended networks less opaque and surface potentially useful introductions, expertise, or opportunities. Federation allows relationship intelligence to extend across trusted circles under strict policies, keeping sensitive and raw interaction data under user control.
8. **Open extensibility.** MCP tools let users connect additional public or personal information sources to Evelyn, without requiring a built-in client for every source.

## Core Principles

- Relationships are not sales leads.
- Evelyn augments human memory rather than replacing human judgment.
- Existing workflows should be enriched rather than replaced.
- Users are never forced to live inside the product.
- Relationship data should remain portable and user-owned.
- AI should assist with maintaining relationships, not automate relationships themselves.
- Evelyn is Fair Source and self-hostable; any paid offerings focus on convenience and ease of use, not on core functionality.

## Competition

Existing relationship intelligence tools such as Mesh, Dex, Affinity, Rings AI, LeadDelta, and Covve are primarily standalone CRM or relationship-management products optimized for sales, recruiting, or structured contact tracking. Intelligence.com is closer to Evelyn in its use cases: analyzing existing relationships, mapping connections from email and calendar data, and surfacing trusted introductions and relevant people.

However, while some of these tools expose AI features, synchronization capabilities, or limited APIs, they generally expect users to entrust them with their relationship data and primarily work within their applications. The data and intelligence remain siloed inside the tool rather than being available as open, agent-native relational infrastructure.

Open-source personal CRMs such as Monica overlap with Evelyn in relationship history, reminders, privacy, and user ownership, but remain primarily manually maintained applications rather than ambient, agent-native systems that continuously build and apply relationship intelligence.

In contrast, Evelyn offers ambient, continuously enriched relationship intelligence while remaining user-owned, self-hostable, and Fair Source, with each release becoming open source under the MIT license after two years. And while it provides a fully agentic experience of its own, it is also designed to integrate deeply with the agents and tools people already use. Through open APIs, MCP integrations, and Agent2Agent interaction, external agents can query and update Evelyn's relationship context and use it as part of broader workflows.

When paired with a general-purpose agent harness such as OpenClaw, Evelyn's relationship intelligence and openness unlock broader workflows that raw connectors alone cannot provide. Instead of making the external agent reach into LinkedIn, calendars, and contacts as separate live systems and reconstruct relationship context itself, it can ask Evelyn to reason over a single enriched relationship graph with summarized interaction history, derived signals, and cross-source correlation. The result is a simpler integration surface and a much richer foundation for continuity, recall, prioritization, and relationship-aware actions across other tools.
