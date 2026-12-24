package tests

import (
	"net/http"
	"net/http/httptest"
	"testing"

	"governance-blockchain-service/internal/api"
)

func TestRequireToken(t *testing.T) {
	ok := http.HandlerFunc(func(w http.ResponseWriter, _ *http.Request) { w.WriteHeader(http.StatusOK) })
	cases := []struct {
		name, configured, sent, path string
		want                         int
	}{
		{"missing token rejected", "secret", "", "/api/v1/anchors", http.StatusUnauthorized},
		{"wrong token rejected", "secret", "nope", "/api/v1/anchors/abc", http.StatusUnauthorized},
		{"right token accepted", "secret", "secret", "/api/v1/anchors", http.StatusOK},
		{"health stays open", "secret", "", "/health", http.StatusOK},
		{"unset token leaves it open", "", "", "/api/v1/anchors", http.StatusOK},
	}
	for _, c := range cases {
		request := httptest.NewRequest(http.MethodGet, c.path, nil)
		if c.sent != "" {
			request.Header.Set(api.TokenHeader, c.sent)
		}
		response := httptest.NewRecorder()
		api.RequireToken(c.configured, ok).ServeHTTP(response, request)
		if response.Code != c.want {
			t.Errorf("%s: got %d, want %d", c.name, response.Code, c.want)
		}
	}
}
