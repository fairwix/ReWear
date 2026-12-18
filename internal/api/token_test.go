package api

import (
	"crypto/rand"
	"crypto/rsa"
	"net/http/httptest"
	"testing"
	"time"

	"github.com/golang-jwt/jwt/v5"
	"github.com/google/uuid"
)

func TestAuthenticate(t *testing.T) {
	key, err := rsa.GenerateKey(rand.Reader, 2048)
	if err != nil {
		t.Fatal(err)
	}
	for _, tc := range []struct {
		name   string
		change func(*Claims)
		status int
	}{
		{"valid", func(c *Claims) {}, 200},
		{"expired", func(c *Claims) { c.ExpiresAt = jwt.NewNumericDate(time.Now().Add(-time.Hour)) }, 401},
		{"missing expiration", func(c *Claims) { c.ExpiresAt = nil }, 401},
		{"issuer", func(c *Claims) { c.Issuer = "other" }, 401},
		{"audience", func(c *Claims) { c.Audience = nil }, 401},
		{"subject", func(c *Claims) { c.Subject = "bad" }, 401},
		{"role", func(c *Claims) { c.Role = "other" }, 403},
	} {
		t.Run(tc.name, func(t *testing.T) {
			c := Claims{Role: "customer", RegisteredClaims: jwt.RegisteredClaims{Subject: uuid.NewString(), Issuer: Issuer, Audience: jwt.ClaimStrings{Audience}, ExpiresAt: jwt.NewNumericDate(time.Now().Add(Lifetime))}}
			tc.change(&c)
			raw, err := jwt.NewWithClaims(jwt.SigningMethodRS256, c).SignedString(key)
			if err != nil {
				t.Fatal(err)
			}
			r := httptest.NewRequest("GET", "/", nil)
			r.Header.Set("Authorization", "Bearer "+raw)
			w := httptest.NewRecorder()
			got := Authenticate(w, r, &key.PublicKey)
			if w.Code != tc.status || (got != nil) != (tc.status == 200) {
				t.Fatal(w.Code)
			}
		})
	}
}

func TestTokenTransport(t *testing.T) {
	key, err := rsa.GenerateKey(rand.Reader, 2048)
	if err != nil {
		t.Fatal(err)
	}
	c := Claims{Role: "customer", RegisteredClaims: jwt.RegisteredClaims{
		Subject: uuid.NewString(), Issuer: Issuer, Audience: jwt.ClaimStrings{Audience}, ExpiresAt: jwt.NewNumericDate(time.Now().Add(Lifetime)),
	}}
	raw, err := jwt.NewWithClaims(jwt.SigningMethodRS256, c).SignedString(key)
	if err != nil {
		t.Fatal(err)
	}
	ws := "/hubs/notifications?access_token=" + raw
	for _, tc := range []struct {
		name, path string
		headers    []string
		want       int
	}{
		{"websocket", ws, nil, 200},
		{"http query", "/api/auth/me?access_token=" + raw, nil, 401},
		{"ambiguous query", ws + "&access_token=" + raw, nil, 401},
		{"ambiguous authorization", "/api/auth/me", []string{"Bearer " + raw, "Bearer " + raw}, 401},
		{"invalid authorization with query", ws, []string{"Basic token"}, 401},
		{"case insensitive scheme", "/api/auth/me", []string{"bearer " + raw}, 200},
	} {
		t.Run(tc.name, func(t *testing.T) {
			r := httptest.NewRequest("GET", tc.path, nil)
			for _, value := range tc.headers {
				r.Header.Add("Authorization", value)
			}
			w := httptest.NewRecorder()
			got := Authenticate(w, r, &key.PublicKey)
			if w.Code != tc.want || (got != nil) != (tc.want == 200) {
				t.Fatalf("status %d, want %d", w.Code, tc.want)
			}
		})
	}
}
