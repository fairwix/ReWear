package main

import (
	"strings"
	"testing"
)

func TestCredentials(t *testing.T) {
	c := credentials{"  Alex@Example.ORG ", "password"}
	if !c.valid() || c.Email != "alex@example.org" {
		t.Fatal(c.Email)
	}
	for _, bad := range []credentials{{"no-address", "password"}, {c.Email, "short"}, {c.Email, strings.Repeat("я", 37)}} {
		if bad.valid() {
			t.Error("accepted invalid credentials")
		}
	}
}
