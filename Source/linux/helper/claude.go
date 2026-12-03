package main

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"reflect"
	"slices"
	"time"
)

const claudeCacheKey = "claude-statusline"

func recordClaudeUsage(input io.Reader, path string) error {
	data, err := io.ReadAll(io.LimitReader(input, maxServerLine+1))
	if err != nil {
		return err
	}
	if len(data) > maxServerLine {
		return errors.New("oversized status-line payload")
	}
	snapshot, err := parseClaudeUsage(data, time.Now())
	if err != nil || snapshot == nil {
		return err
	}
	return saveCache(path, claudeCacheKey, snapshot)
}

func parseClaudeUsage(data []byte, now time.Time) (*usageSnapshot, error) {
	var payload struct {
		RateLimits map[string]json.RawMessage `json:"rate_limits"`
	}
	if err := json.Unmarshal(data, &payload); err != nil {
		return nil, err
	}
	bucket := quotaBucket{ID: "claude", Name: "Claude Code", Windows: make([]quotaWindow, 0, 2)}
	for _, limit := range []struct {
		key     string
		minutes float64
	}{{"five_hour", 300}, {"seven_day", 10080}} {
		var fields map[string]json.RawMessage
		if json.Unmarshal(payload.RateLimits[limit.key], &fields) != nil {
			continue
		}
		used := numeric[float64](fields["used_percentage"])
		resetsAt := numeric[int64](fields["resets_at"])
		if used == nil || *used < 0 || *used > 100 ||
			resetsAt == nil || *resetsAt <= now.Unix() || *resetsAt > 253402300799 {
			continue
		}
		minutes, remaining := limit.minutes, 100-*used
		bucket.Windows = append(bucket.Windows, quotaWindow{
			DurationLabel:      durationLabel("", &minutes),
			WindowDurationMins: &minutes,
			RemainingPercent:   &remaining,
			ResetsAt:           resetsAt,
		})
	}
	if len(bucket.Windows) == 0 {
		// The CLI omits limits before a session's first response. Keep any
		// previous report until its own windows expire.
		return nil, nil
	}
	return &usageSnapshot{FetchedAt: now.UTC(), Buckets: []quotaBucket{bucket}}, nil
}

func claudeUsageView(path string, now time.Time) view {
	snapshot := loadCache(path, claudeCacheKey, now)
	if snapshot == nil {
		return view{Connection: "Waiting for Claude Code",
			Detail: "Set up the Claude Code status line in Preferences, then use the CLI to receive quota."}
	}
	for i := range snapshot.Buckets {
		bucket := &snapshot.Buckets[i]
		bucket.Windows = slices.DeleteFunc(bucket.Windows, func(window quotaWindow) bool {
			return window.ResetsAt == nil || *window.ResetsAt <= now.Unix()
		})
		if len(bucket.Windows) > 0 {
			return view{Snapshot: snapshot, Connection: "Last reported by Claude Code"}
		}
	}
	return view{Connection: "Waiting for Claude Code",
		Detail: "The reported quota has expired. Use Claude Code to receive an updated report."}
}

func serveClaudeUsage(ctx context.Context, commands <-chan string, path string, emit func(any)) {
	timer := time.NewTicker(5 * time.Second)
	defer timer.Stop()
	var previous view
	update := func(force bool) {
		current := claudeUsageView(path, time.Now())
		if force || !reflect.DeepEqual(previous, current) {
			emit(map[string]any{"type": "view", "view": current})
			previous = current
		}
	}
	update(true)
	for {
		select {
		case <-ctx.Done():
			return
		case <-timer.C:
			update(false)
		case command, ok := <-commands:
			if !ok {
				return
			}
			if command == "refresh" {
				update(true)
			} else {
				emit(map[string]string{"type": "error", "message": "Unknown helper command."})
			}
		}
	}
}
