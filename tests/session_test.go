package tests

import (
	"bytes"
	"encoding/json"
	"net/http"
	"os"
	"testing"
	"time"

	"github.com/google/uuid"
)

func TestRefreshSession(t *testing.T) {
	addr := os.Getenv("AUTH_ADDR")
	if addr == "" {
		t.Skip("run scripts/test-go.sh")
	}
	base := "http://" + addr + "/api/auth/"
	credentials := object{"email": uuid.NewString() + "@example.org", "password": "test-password"}
	request(t, base+"register", credentials, "", 201)

	call := func(action string, cookie *http.Cookie, origin string, want int) (*http.Cookie, string) {
		t.Helper()
		var data []byte
		if action == "login" {
			data, _ = json.Marshal(credentials)
		}
		r, err := http.NewRequest("POST", base+action, bytes.NewReader(data))
		if err != nil {
			t.Fatal(err)
		}
		r.Header.Set("Content-Type", "application/json")
		if cookie != nil {
			r.AddCookie(cookie)
		}
		if origin != "" {
			r.Header.Set("Origin", origin)
		}
		res, err := client.Do(r)
		if err != nil {
			t.Fatal(err)
		}
		defer res.Body.Close()
		if res.StatusCode != want || res.Header.Get("Cache-Control") != "no-store" {
			t.Fatalf("%s status %d, want %d with no-store", action, res.StatusCode, want)
		}
		if want == 403 {
			return nil, ""
		}
		cookies := res.Cookies()
		if len(cookies) != 1 || !cookies[0].HttpOnly || cookies[0].SameSite != http.SameSiteStrictMode {
			t.Fatal("missing or unsafe refresh cookie")
		}
		c := cookies[0]
		if want != 200 {
			if c.MaxAge >= 0 || c.Value != "" {
				t.Fatal("cookie was not cleared")
			}
			return nil, ""
		}
		var body object
		if json.NewDecoder(res.Body).Decode(&body) != nil || body["expires_in"] != float64(900) || body["refresh_token"] != nil {
			t.Fatal("wrong session response")
		}
		token, _ := body["access_token"].(string)
		if token == "" || c.Value == "" || !c.Expires.After(time.Now()) {
			t.Fatal("missing token or expiration")
		}
		return c, token
	}

	call("refresh", nil, "", 401)
	first, access := call("login", nil, "", 200)
	device, _ := call("login", nil, "", 200)
	call("refresh", first, "https://other.invalid", 403)
	second, newAccess := call("refresh", first, "", 200)
	if first.Value == second.Value || !first.Expires.Equal(second.Expires) || access == newAccess {
		t.Fatal("tokens must rotate without extending refresh expiration")
	}
	request(t, base+"me", nil, newAccess, 200)
	call("refresh", first, "", 401)
	call("refresh", second, "", 401)
	other, _ := call("refresh", device, "", 200)
	call("logout", other, "https://other.invalid", 403)
	call("logout", other, "", 204)
	call("refresh", other, "", 401)
	call("logout", nil, "", 204)
}
