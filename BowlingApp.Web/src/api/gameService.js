
const API_BASE_URL = import.meta.env.VITE_API_URL || "http://localhost:5035/api/game";

export const gameService = {
    createGame: async (playerNames) => {
        try {
            const response = await fetch(API_BASE_URL, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(playerNames)
            });

            if (!response.ok) throw new Error('System error: Hindi makagawa ng game.');
            return await response.json();
        } catch (error) {
            console.error("Create Game Error:", error);
            throw error;
        }
    },
    getGame: async (gameId) => {
        try {
            const response = await fetch(`${API_BASE_URL}/${gameId}`);
            if (!response.ok) throw new Error('System error: Hindi mahanap ang game.');
            return await response.json();
        } catch (error) {
            console.error("Get Game Error:", error);
            throw error;
        }
    },

    rollBall: async (gameId, playerId, pins) => {
        try {
            const response = await fetch(`${API_BASE_URL}/${gameId}/roll`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ 
                    playerId: parseInt(playerId), 
                    pins: parseInt(pins) 
                })
            });

            if (!response.ok) {
                const errorData = await response.text();
                throw new Error(errorData || 'System error: Failed to submit roll.');
            }

            return true;
        } catch (error) {
            console.error("Roll Ball Error:", error);
            throw error;
        }
    }
};

export default gameService;
