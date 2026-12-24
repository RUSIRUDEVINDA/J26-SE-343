package api

import (
	"crypto/sha256"
	"crypto/subtle"
	"net/http"
	"strings"
)

// TokenHeader carries the shared secret between the .NET API and this service.
const TokenHeader = "X-Api-Key"

// RequireToken rejects /api/ requests that do not carry the shared token. Health and metrics stay open.
// An empty token leaves the service open, which is only acceptable for local development.
func RequireToken(token string, next http.Handler) http.Handler {
	if token == "" {
		return next
	}
	expected := sha256.Sum256([]byte(token))
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if strings.HasPrefix(r.URL.Path, "/api/") {
			supplied := sha256.Sum256([]byte(r.Header.Get(TokenHeader)))
			if subtle.ConstantTimeCompare(supplied[:], expected[:]) != 1 {
				http.Error(w, `{"error":"missing or invalid API token"}`, http.StatusUnauthorized)
				return
			}
		}
		next.ServeHTTP(w, r)
	})
}
