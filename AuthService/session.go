package main

import (
	"crypto/rand"
	"crypto/sha256"
	"encoding/base64"
	"errors"
	"net"
	"net/http"
	"strings"
	"time"

	"github.com/fairwix/ReWear/internal/api"
	"github.com/golang-jwt/jwt/v5"
	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
)

const (
	sessionLifetime = 7 * 24 * time.Hour
	refreshCookie   = "rewear_refresh"
)

type account struct {
	ID    string `json:"id"`
	Email string `json:"email"`
	Role  string `json:"role"`
}

func cookieFor(r *http.Request, value string, expires time.Time) *http.Cookie {
	host, _, err := net.SplitHostPort(r.Host)
	if err != nil {
		host = strings.Trim(r.Host, "[]")
	}
	// TLS may terminate at the gateway. Only the local HTTP demo needs an exception.
	local := host == "localhost" || net.ParseIP(host).IsLoopback()
	c := &http.Cookie{
		Name: refreshCookie, Value: value, Path: "/api/auth/",
		HttpOnly: true, Secure: r.TLS != nil || !local, SameSite: http.SameSiteStrictMode,
		Expires: expires.UTC(),
	}
	if value == "" {
		c.MaxAge = -1
		c.Expires = time.Unix(1, 0).UTC()
	}
	return c
}

func refreshDigest(r *http.Request) []byte {
	cookies := r.CookiesNamed(refreshCookie)
	if len(cookies) != 1 || len(cookies[0].Value) != base64.RawURLEncoding.EncodedLen(32) {
		return nil
	}
	raw, err := base64.RawURLEncoding.Strict().DecodeString(cookies[0].Value)
	if err != nil || len(raw) != 32 {
		return nil
	}
	digest := sha256.Sum256(raw)
	return digest[:]
}

const revokeSession = `DELETE FROM refresh_sessions
 WHERE id=(SELECT session_id FROM refresh_tokens WHERE digest=$1)`

func (a auth) startSession(w http.ResponseWriter, r *http.Request, user account) {
	ctx := r.Context()
	tx, err := a.db.Begin(ctx)
	if err != nil {
		api.Unavailable(w)
		return
	}
	defer tx.Rollback(ctx)

	// Limit cleanup work per login, including digests from previous rotations.
	_, err = tx.Exec(ctx, `DELETE FROM refresh_sessions WHERE id IN
 (SELECT id FROM refresh_sessions WHERE expires_at<=now() ORDER BY expires_at LIMIT 32 FOR UPDATE SKIP LOCKED)`)
	if err != nil {
		api.Unavailable(w)
		return
	}
	if digest := refreshDigest(r); digest != nil {
		if _, err = tx.Exec(ctx, revokeSession, digest); err != nil {
			api.Unavailable(w)
			return
		}
	}
	var id string
	expires := time.Now().Add(sessionLifetime)
	err = tx.QueryRow(ctx, `INSERT INTO refresh_sessions(user_id,expires_at) VALUES($1,$2) RETURNING id`, user.ID, expires).Scan(&id)
	if err != nil {
		api.Unavailable(w)
		return
	}
	a.issue(w, r, tx, user, id, expires)
}

func (a auth) issue(w http.ResponseWriter, r *http.Request, tx pgx.Tx, user account, id string, expires time.Time) {
	ctx := r.Context()
	claims := api.Claims{Role: user.Role, RegisteredClaims: jwt.RegisteredClaims{
		ID: uuid.NewString(), Subject: user.ID, Issuer: api.Issuer, Audience: jwt.ClaimStrings{api.Audience},
		ExpiresAt: jwt.NewNumericDate(time.Now().Add(api.Lifetime)),
	}}
	access, err := jwt.NewWithClaims(jwt.SigningMethodRS256, claims).SignedString(a.key)
	if err != nil {
		api.Unavailable(w)
		return
	}
	var raw [32]byte
	rand.Read(raw[:])
	digest := sha256.Sum256(raw[:])
	_, err = tx.Exec(ctx, "INSERT INTO refresh_tokens(digest,session_id) VALUES($1,$2)", digest[:], id)
	if err != nil || tx.Commit(ctx) != nil {
		api.Unavailable(w)
		return
	}
	http.SetCookie(w, cookieFor(r, base64.RawURLEncoding.EncodeToString(raw[:]), expires))
	api.JSON(w, http.StatusOK, map[string]any{"access_token": access, "expires_in": int(api.Lifetime.Seconds()), "user": user})
}

func (a auth) refresh(w http.ResponseWriter, r *http.Request) {
	deny := func() {
		http.SetCookie(w, cookieFor(r, "", time.Time{}))
		api.Error(w, http.StatusUnauthorized, "INVALID_SESSION", "Войдите снова, чтобы продолжить")
	}
	digest := refreshDigest(r)
	if digest == nil {
		deny()
		return
	}
	ctx := r.Context()
	tx, err := a.db.Begin(ctx)
	if err != nil {
		api.Unavailable(w)
		return
	}
	defer tx.Rollback(ctx)
	var user account
	var id string
	var expires time.Time
	var locked bool
	// All generations of the same session take the same row lock before rotating.
	err = tx.QueryRow(ctx, `SELECT s.id,s.expires_at,u.id,u.email_normalized,u.role,
 COALESCE(u.locked_until>now(),false)
 FROM refresh_sessions s JOIN refresh_tokens t ON t.session_id=s.id
 JOIN users u ON u.id=s.user_id WHERE t.digest=$1 FOR UPDATE OF s`, digest).
		Scan(&id, &expires, &user.ID, &user.Email, &user.Role, &locked)
	if errors.Is(err, pgx.ErrNoRows) {
		deny()
		return
	}
	if err != nil {
		api.Unavailable(w)
		return
	}
	result, err := tx.Exec(ctx, "UPDATE refresh_tokens SET consumed=true WHERE digest=$1 AND NOT consumed", digest)
	if err != nil {
		api.Unavailable(w)
		return
	}
	if result.RowsAffected() != 1 || locked || !expires.After(time.Now()) {
		// Replaying a spent token invalidates its successor, not other devices.
		if _, err = tx.Exec(ctx, "DELETE FROM refresh_sessions WHERE id=$1", id); err != nil || tx.Commit(ctx) != nil {
			api.Unavailable(w)
			return
		}
		deny()
		return
	}
	a.issue(w, r, tx, user, id, expires)
}

func (a auth) logout(w http.ResponseWriter, r *http.Request) {
	if digest := refreshDigest(r); digest != nil {
		if _, err := a.db.Exec(r.Context(), revokeSession, digest); err != nil {
			api.Unavailable(w)
			return
		}
	}
	http.SetCookie(w, cookieFor(r, "", time.Time{}))
	w.WriteHeader(http.StatusNoContent)
}
