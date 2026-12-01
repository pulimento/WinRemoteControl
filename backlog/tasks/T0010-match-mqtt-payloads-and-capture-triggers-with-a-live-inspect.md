---
id: "T0010"
title: "Match MQTT payloads and capture triggers with a live inspector"
release: "1.2.0"
priority: 3
size: "L"
state: "done"
created: "2026-12-01T06:49:57+01:00"
done: "2026-12-01T07:01:24+01:00"
tags: ["mqtt"]
---

## Specification

- Match exact topics with either any payload or exact bytes (including empty or binary). Prefer exact payload over topic-only fallback and dispatch once. Reject duplicates. Preserve existing settings, YAML profiles, and command safety checks.
- Add Mappings > Fast Add and a Settings > MQTT Debug tab using the same capture controls. Show time, topic, payload, and retained flags. Filter topic/payload live, hide $SYS by default, clear while listening, and bound capture memory. Select a message and action to add a draft mapping through Settings Save. Flag changing command-envelope metadata.
- Use a temporary client with saved broker settings and a unique client ID to subscribe to # and $SYS/#. Surface connection and subscription failures. Pause all actions while inspecting and discard queued commands across inspection boundaries. Preserve Enabled and Stop choices.
- Validate with loopback MQTT and launch Debug.
## Current state

Implemented on master in the working tree. Debug UI and loopback tests cover exact payload precedence, profile compatibility, traffic capture, filtering and clearing, subscription rejection, saving a captured mapping, and inspection pause. The Debug application was launched. The user verified that the feature works on their PC.
