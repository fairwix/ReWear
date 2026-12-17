package api

import (
	"crypto/rsa"
	"net/http"
	"strings"
	"time"

	"github.com/golang-jwt/jwt/v5"
	"github.com/google/uuid"
)

const (
	Issuer   = "rewear-auth"
	Audience = "rewear-api"
	Lifetime = 15 * time.Minute
)

type Claims struct {
	jwt.RegisteredClaims
	Role string `json:"role"`
}

func Authenticate(w http.ResponseWriter, r *http.Request, key *rsa.PublicKey) *Claims {
	raw, ok := strings.CutPrefix(r.Header.Get("Authorization"), "Bearer ")
	if !ok && r.URL.Path == "/hubs/notifications" {
		raw = r.URL.Query().Get("access_token")
	}
	var c Claims
	_, err := jwt.ParseWithClaims(raw, &c, func(*jwt.Token) (any, error) { return key, nil },
		jwt.WithValidMethods([]string{"RS256"}), jwt.WithIssuer(Issuer), jwt.WithAudience(Audience), jwt.WithExpirationRequired())
	id, idErr := uuid.Parse(c.Subject)
	if err != nil || idErr != nil || id == uuid.Nil {
		Error(w, 401, "UNAUTHORIZED", "Требуется вход")
		return nil
	}
	if c.Role != "customer" && c.Role != "admin" {
		Error(w, 403, "FORBIDDEN", "Недостаточно прав")
		return nil
	}
	c.Subject = id.String()
	return &c
}
