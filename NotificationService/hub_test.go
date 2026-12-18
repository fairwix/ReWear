package main

import (
	"sync"
	"testing"
)

func TestHubIsolationAndCapacity(t *testing.T) {
	var h hub
	other, leave := h.subscribe("other")
	defer leave()
	var closeAll []func()
	for i := 0; i < maxConnectionsPerUser; i++ {
		ch, close := h.subscribe("reader")
		if ch == nil {
			t.Fatal("connection rejected below the limit")
		}
		closeAll = append(closeAll, close)
		h.notify("reader")
		h.notify("reader")
		if len(ch) != 1 || len(other) != 0 {
			t.Fatal("wrong recipient or duplicate wakeup")
		}
	}
	if ch, _ := h.subscribe("reader"); ch != nil {
		t.Fatal("connection limit ignored")
	}
	for _, close := range closeAll {
		close()
	}
	if len(h.clients) != 1 {
		t.Fatal("disconnected user retained")
	}
	ch, close := h.subscribe("reader")
	if ch == nil {
		t.Fatal("slot was not released")
	}
	close()
}

func TestHubConcurrentDisconnect(t *testing.T) {
	var h hub
	var group sync.WaitGroup
	for i := 0; i < 32; i++ {
		group.Go(func() {
			for j := 0; j < 20; j++ {
				if ch, leave := h.subscribe("reader"); ch != nil {
					h.notify("reader")
					leave()
				}
			}
		})
	}
	group.Wait()
	if len(h.clients) != 0 {
		t.Fatal("leaked connection")
	}
}
