package main

import (
	"fmt"
	"path/filepath"
	"testing"
	"time"
)

func TestClaudeUsageExpiry(t *testing.T) {
	now := time.Unix(1_800_000_000, 0)
	data := fmt.Appendf(nil, `{"rate_limits":{
		"five_hour":{"used_percentage":23.5,"resets_at":%d},
		"seven_day":{"used_percentage":0,"resets_at":%d}}}`, now.Unix()+60, now.Unix()+3600)
	snapshot, err := parseClaudeUsage(data, now)
	if err != nil || snapshot == nil || len(snapshot.Buckets[0].Windows) != 2 {
		t.Fatalf("expected both windows, got %v, %v", snapshot, err)
	}
	path := filepath.Join(t.TempDir(), "claude.json")
	if err := saveCache(path, claudeCacheKey, snapshot); err != nil {
		t.Fatal(err)
	}
	afterReset := claudeUsageView(path, now.Add(time.Minute))
	if afterReset.Snapshot == nil {
		t.Fatal("the weekly limit should remain visible after the five-hour limit resets")
	}
	windows := afterReset.Snapshot.Buckets[0].Windows
	if len(windows) != 1 || *windows[0].WindowDurationMins != 10080 || *windows[0].RemainingPercent != 100 {
		t.Fatalf("expected only the weekly window with full quota remaining, got %+v", windows)
	}
	if v := claudeUsageView(path, now.Add(time.Hour)); v.Snapshot != nil {
		t.Fatalf("expected both expired windows to disappear, got %+v", v)
	}
}

func TestClaudeUsageIgnoresInvalidWindows(t *testing.T) {
	now := time.Unix(1_800_000_000, 0)
	for _, input := range []string{
		`{}`,
		`{"rate_limits":{"five_hour":{"used_percentage":-1,"resets_at":1800000060}}}`,
		`{"rate_limits":{"five_hour":{"used_percentage":23,"resets_at":1800000000}}}`,
		`{"rate_limits":{"spend_limit":{"used_percentage":42,"resets_at":1800000060}}}`,
	} {
		if v, err := parseClaudeUsage([]byte(input), now); v != nil || err != nil {
			t.Errorf("expected no quota from %s, got %v, %v", input, v, err)
		}
	}
}
