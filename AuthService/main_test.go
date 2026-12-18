package main

import (
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"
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

func TestRefreshCookie(t *testing.T) {
	for _, tt := range []struct {
		url    string
		secure bool
	}{
		{"http://127.0.0.1:8090/", false},
		{"http://localhost:8090/", false},
		{"https://localhost/", true},
		{"http://shop.example.org/", true}, // TLS terminates at the gateway.
		{"https://shop.example.org/", true},
	} {
		t.Run(tt.url, func(t *testing.T) {
			r := httptest.NewRequest(http.MethodPost, tt.url, nil)
			cookie := cookieFor(r, strings.Repeat("A", 43), time.Now().Add(sessionLifetime))
			if cookie.Secure != tt.secure || !cookie.HttpOnly || cookie.Domain != "" ||
				cookie.Path != "/api/auth/" || cookie.SameSite != http.SameSiteStrictMode {
				t.Fatal("incorrect refresh cookie scope")
			}
			r.AddCookie(cookie)
			if len(refreshDigest(r)) != 32 {
				t.Fatal("valid token was not recognized")
			}
			r.AddCookie(cookie)
			if refreshDigest(r) != nil {
				t.Fatal("ambiguous token accepted")
			}
			clear := cookieFor(r, "", time.Time{})
			if clear.MaxAge >= 0 || clear.Path != cookie.Path || clear.Name != cookie.Name {
				t.Fatal("cookie was not expired")
			}
		})
	}
}
