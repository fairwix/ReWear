package main

import (
	"context"
	"crypto/rsa"
	_ "embed"
	"errors"
	"log"
	"net/http"
	"net/mail"
	"os"
	"strings"
	"time"

	"github.com/fairwix/ReWear/internal/api"
	"github.com/golang-jwt/jwt/v5"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
	"golang.org/x/crypto/bcrypt"
)

//go:embed schema.sql
var schema string

type auth struct {
	db    *pgxpool.Pool
	key   *rsa.PrivateKey
	dummy []byte
}

type credentials struct {
	Email    string `json:"email"`
	Password string `json:"password"`
}

func (c *credentials) valid() bool {
	c.Email = strings.ToLower(strings.TrimSpace(c.Email))
	address, err := mail.ParseAddress(c.Email)
	return err == nil && address.Address == c.Email && len(c.Email) <= 254 && len(c.Password) >= 8 && len(c.Password) <= 72
}

func main() {
	api.HealthCommand()
	api.Telemetry("auth")
	db := api.Database(schema)
	if os.Getenv("BOOTSTRAP_DEMO") == "1" && len(os.Args) == 1 {
		for _, seed := range []struct{ email, password, role string }{
			{"admin@rewear.test", api.Env("ADMIN_PASSWORD"), "admin"},
			{"one@rewear.test", api.Env("DEMO_PASSWORD"), "customer"},
			{"two@rewear.test", api.Env("DEMO_PASSWORD"), "customer"},
		} {
			c := credentials{seed.email, seed.password}
			if !c.valid() {
				log.Fatal("invalid bootstrap credentials")
			}
			if _, err := create(context.Background(), db, c, seed.role); err != nil && !errors.Is(err, pgx.ErrNoRows) {
				log.Fatal("bootstrap failed")
			}
		}
	}
	if len(os.Args) == 2 && os.Args[1] == "create-admin" {
		c := credentials{api.Env("ADMIN_EMAIL"), api.Env("ADMIN_PASSWORD")}
		if !c.valid() {
			log.Fatal("invalid email or password (8–72 bytes)")
		}
		if _, err := create(context.Background(), db, c, "admin"); errors.Is(err, pgx.ErrNoRows) {
			log.Fatal("email already registered")
		} else if err != nil {
			log.Fatal("cannot create admin")
		}
		log.Print("admin created")
		return
	}
	pem, err := os.ReadFile(api.Env("JWT_PRIVATE_KEY_FILE"))
	if err != nil {
		log.Fatal(err)
	}
	key, err := jwt.ParseRSAPrivateKeyFromPEM(pem)
	if err != nil || key.N.BitLen() < 2048 {
		log.Fatal("invalid RSA private key")
	}
	api.Run("127.0.0.1:8081", routes(db, key))
}

func routes(db *pgxpool.Pool, key *rsa.PrivateKey) http.Handler {
	dummy, err := bcrypt.GenerateFromPassword([]byte("dummy"), bcrypt.DefaultCost)
	if err != nil {
		panic(err)
	}
	a := auth{db, key, dummy}
	mux := http.NewServeMux()
	slots := make(chan struct{}, 10)
	limited := func(handler http.HandlerFunc) http.HandlerFunc {
		return func(w http.ResponseWriter, r *http.Request) {
			select {
			case slots <- struct{}{}:
				defer func() { <-slots }()
				handler(w, r)
			default:
				api.Error(w, 429, "BUSY", "Повторите запрос позже")
			}
		}
	}
	mux.HandleFunc("POST /api/auth/register", limited(a.register))
	mux.HandleFunc("POST /api/auth/login", limited(a.login))
	mux.HandleFunc("GET /api/auth/me", a.me)
	return api.Server(db, mux)
}

func create(ctx context.Context, db *pgxpool.Pool, c credentials, role string) (string, error) {
	hash, err := bcrypt.GenerateFromPassword([]byte(c.Password), bcrypt.DefaultCost)
	if err != nil {
		return "", err
	}
	var id string
	err = db.QueryRow(ctx, `INSERT INTO users(email_normalized,password_hash,role)
 VALUES($1,$2,$3) ON CONFLICT DO NOTHING RETURNING id`, c.Email, string(hash), role).Scan(&id)
	return id, err
}

func (a auth) register(w http.ResponseWriter, r *http.Request) {
	var c credentials
	if !api.Decode(w, r, &c) {
		return
	}
	if !c.valid() {
		api.Error(w, 422, "INVALID_CREDENTIALS", "Укажите email и пароль длиной 8–72 байта")
		return
	}
	id, err := create(r.Context(), a.db, c, "customer")
	if errors.Is(err, pgx.ErrNoRows) {
		api.Error(w, 409, "EMAIL_TAKEN", "Этот email уже зарегистрирован")
		return
	}
	if err != nil {
		api.Unavailable(w)
		return
	}
	api.JSON(w, 201, map[string]string{"user_id": id, "role": "customer"})
}

func (a auth) login(w http.ResponseWriter, r *http.Request) {
	var c credentials
	if !api.Decode(w, r, &c) {
		return
	}
	reject := func() { api.Error(w, 401, "INVALID_LOGIN", "Неверный email или пароль") }
	if !c.valid() {
		reject()
		return
	}
	ctx := r.Context()
	var id, role, hash string
	err := a.db.QueryRow(ctx, "SELECT id,role,password_hash FROM users WHERE email_normalized=$1", c.Email).Scan(&id, &role, &hash)
	if errors.Is(err, pgx.ErrNoRows) {
		bcrypt.CompareHashAndPassword(a.dummy, []byte(c.Password))
		reject()
		return
	}
	if err != nil {
		api.Unavailable(w)
		return
	}
	match := bcrypt.CompareHashAndPassword([]byte(hash), []byte(c.Password)) == nil
	// Проверка блокировки и учёт попытки атомарны даже при параллельном входе.
	result, err := a.db.Exec(ctx, `UPDATE users SET
 failed_login_count=CASE WHEN $2 OR failed_login_count>=4 THEN 0 ELSE failed_login_count+1 END,
 locked_until=CASE WHEN NOT $2 AND failed_login_count>=4 THEN now()+interval '15 minutes' END
 WHERE id=$1 AND (locked_until IS NULL OR locked_until<=now())`, id, match)
	if err != nil {
		api.Unavailable(w)
		return
	}
	if !match || result.RowsAffected() == 0 {
		reject()
		return
	}
	claims := api.Claims{Role: role, RegisteredClaims: jwt.RegisteredClaims{
		Subject: id, Issuer: api.Issuer, Audience: jwt.ClaimStrings{api.Audience}, ExpiresAt: jwt.NewNumericDate(time.Now().Add(api.Lifetime)),
	}}
	token, err := jwt.NewWithClaims(jwt.SigningMethodRS256, claims).SignedString(a.key)
	if err != nil {
		api.Unavailable(w)
		return
	}
	api.JSON(w, 200, map[string]any{"access_token": token, "expires_in": int(api.Lifetime.Seconds()), "user": map[string]string{"id": id, "role": role}})
}

func (a auth) me(w http.ResponseWriter, r *http.Request) {
	c := api.Authenticate(w, r, &a.key.PublicKey)
	if c == nil {
		return
	}
	var email, role string
	err := a.db.QueryRow(r.Context(), "SELECT email_normalized,role FROM users WHERE id=$1", c.Subject).Scan(&email, &role)
	if errors.Is(err, pgx.ErrNoRows) {
		api.Error(w, 401, "UNAUTHORIZED", "Требуется вход")
		return
	}
	if err != nil {
		api.Unavailable(w)
		return
	}
	api.JSON(w, 200, map[string]string{"id": c.Subject, "email": email, "role": role})
}
