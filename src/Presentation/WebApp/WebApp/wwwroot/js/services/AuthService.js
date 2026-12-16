import { roleFromAccessToken } from "../config/roleAccess.js";
import { bootstrapApiCandidates } from "../utils/net.js";

export const AuthService = {
    async login(serverUrl, login, password) {
        const url = `${serverUrl}/api/Auth/login`;
        const response = await fetch(url, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({ login, password })
        });
        if (!response.ok) {
            throw new Error('Ошибка авторизации');
        }
        const data = await response.json();

        if (data.mustChangePassword) {
            localStorage.setItem('serverUrl', serverUrl);
            return data;
        }

        localStorage.setItem('jwtToken', data.accessToken);
        localStorage.setItem('refreshToken', data.refreshToken);
        localStorage.setItem('tokenExpiresAt', data.expiresAt);
        localStorage.setItem('username', login);
        localStorage.setItem('serverUrl', serverUrl);
        
        return data;
    },

    async changePassword(serverUrl, login, currentPassword, newPassword) {
        const url = `${serverUrl}/api/Auth/change-password`;
        const response = await fetch(url, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({ login, currentPassword, newPassword })
        });
        if (!response.ok) {
            const text = await response.text();
            throw new Error(text || 'Не удалось сменить пароль');
        }
    },

    async refreshToken() {
        const refreshToken = localStorage.getItem('refreshToken');
        const serverUrl = this.getServerUrl();
        
        if (!refreshToken) {
            throw new Error('Refresh токен не найден');
        }

        const url = `${serverUrl}/api/Auth/refresh`;
        const response = await fetch(url, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({ refreshToken })
        });

        if (!response.ok) {
            this.logout();
            throw new Error('Ошибка обновления токена');
        }

        const data = await response.json();
        localStorage.setItem('jwtToken', data.accessToken);
        if (data.refreshToken)
            localStorage.setItem('refreshToken', data.refreshToken);
        localStorage.setItem('tokenExpiresAt', data.expiresAt);
        
        return data;
    },

    async logout() {
        const refreshToken = localStorage.getItem('refreshToken');
        const serverUrl = this.getServerUrl();
        
        if (refreshToken) {
            try {
                const url = `${serverUrl}/api/Auth/logout`;
                await fetch(url, {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json'
                    },
                    body: JSON.stringify({ refreshToken })
                });
            } catch (error) {
                console.warn('Ошибка при выходе на сервере:', error);
            }
        }

        localStorage.removeItem('jwtToken');
        localStorage.removeItem('refreshToken');
        localStorage.removeItem('tokenExpiresAt');
        localStorage.removeItem('username');
    },

    getToken() {
        return localStorage.getItem('jwtToken');
    },

    getUsername() {
        return localStorage.getItem('username');
    },

    getRole() {
        return roleFromAccessToken(this.getToken());
    },

    getServerUrl() {
        return localStorage.getItem('serverUrl') || window.location.origin;
    },

    async fetchLoginOptions() {
        for (const base of bootstrapApiCandidates()) {
            try {
                const response = await fetch(`${base}/api/Auth/login-options`);
                if (!response.ok)
                    continue;

                const options = await response.json();
                return { options, apiBase: base };
            }
            catch {
                // следующий кандидат
            }
        }

        return null;
    },

    isTokenExpired() {
        const expiresAt = localStorage.getItem('tokenExpiresAt');
        if (!expiresAt) return true;
        
        const expiryTime = new Date(expiresAt);
        const now = new Date();
        const bufferTime = 5 * 60 * 1000; // 5 минут буфера
        
        return now.getTime() + bufferTime >= expiryTime.getTime();
    },

    async getValidToken() {
        if (this.isTokenExpired()) {
            try {
                await this.refreshToken();
            } catch (error) {
                this.redirectToLogin();
                throw error;
            }
        }
        return this.getToken();
    },

    redirectToLogin() {
        this.logout();
        location.reload();
    },

    async makeAuthenticatedRequest(url, options = {}) {
        url = this.getServerUrl() + url;

        try {
            const token = await this.getValidToken();
            
            const requestOptions = {
                ...options,
                headers: {
                    ...options.headers,
                    'Authorization': `Bearer ${token}`
                }
            };
    
            const response = await fetch(url, requestOptions);
            
            if (response.status === 401) {
                this.redirectToLogin();
                return { result: false, error: 'Unauthorized', value: null };
            }
            
            if (!response.ok) {
                const errorText = await response.text();
                return { result: false, error: errorText, value: null };
            }

            if (options.responseType === "blob") {
                const data = await response.blob();
                return {
                    result: true,
                    error: null,
                    value: data,
                    fileName: contentDispositionFileName(response.headers.get("Content-Disposition"))
                };
            }
            
            try {
                const data = await response.json();
                return { result: true, error: null, value: data };
            } catch (error) {
            }

            try {
                const data = await response.blob();
                return { result: true, error: null, value: data };
            }
            catch (error) {
            }

            return { result: true, error: "нет данных в ответе", value: "" };
            
        } catch (error) {
            if (error.message.includes('обновления токена') || error.message.includes('Refresh токен не найден')) {
                this.redirectToLogin();
            }
            return { result: false, error: error.message, value: null };
        }
    },

    startTokenRefreshTimer() {
        setInterval(async () => {
            if (this.isTokenExpired()) {
                try {
                    await this.refreshToken();
                    console.log('Токен автоматически обновлен');
                } catch (error) {
                    console.error('Ошибка автоматического обновления токена:', error);
                    this.redirectToLogin();
                }
            }
        }, 60000); // Проверка каждую минуту
    }
};

function contentDispositionFileName(header) {
    const text = String(header || "");
    const encoded = /filename\*=UTF-8''([^;]+)/i.exec(text);
    if (encoded)
        return decodeURIComponent(encoded[1]);

    const plain = /filename="?([^";]+)"?/i.exec(text);
    return plain ? plain[1] : "";
}