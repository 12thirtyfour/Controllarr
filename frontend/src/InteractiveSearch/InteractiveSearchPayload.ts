interface GameSearchPayload {
  gameId: number;
}

interface RegionSearchPayload {
  platformId: number;
  regionNumber?: number;
}

type InteractiveSearchPayload = GameSearchPayload | RegionSearchPayload;

export default InteractiveSearchPayload;
