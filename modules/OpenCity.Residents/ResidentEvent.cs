namespace OpenCity.Sim;

/// <summary>What people do that somebody else has to act on. It is told the moment it happens: what comes of it may change what the next person finds.</summary>
public abstract record ResidentEvent;

/// <summary>
/// Somebody leaves for another place: a building's number, or <see cref="Residents.Outside"/>. Exactly one
/// <see cref="ResidentLife.TripEnded"/> has to follow, and it may do so before this has been dealt with.
/// </summary>
/// <param name="Token">Who it is, for as long as the trip lasts; see <see cref="Residents.Token"/>.</param>
/// <param name="Kind">The car they would take, one of <see cref="VehicleKinds"/>.</param>
/// <param name="Commute">To or from work.</param>
/// <param name="RememberedDrive">Commutes: physics seconds this drive took last time, 0 when there is nothing to remember.</param>
/// <param name="RememberedParkRide">Commutes: the same for the whole way, of somebody who last left the car at a car park and rode on.</param>
public sealed record SetsOut(int Resident, int Token, int From, int To, byte Kind, bool Commute, bool CarFree, float RememberedDrive, float RememberedParkRide = 0) : ResidentEvent;

/// <summary>Somebody at home would like to go to this mall, or to the night market, now. The answer is <see cref="ResidentLife.GoShopping"/>, given at once.</summary>
public sealed record WantsToShop(int Resident, int Home, int Mall, bool CarFree) : ResidentEvent;

/// <summary>
/// Somebody who lives outside has finished work and would like to go by this mall on the way home. The answer is <see cref="ResidentLife.GoShopping"/>,
/// given at once; whoever is not sent to any goes straight home.
/// </summary>
public sealed record WantsToShopAfterWork(int Resident, int Firm, int Mall) : ResidentEvent;

/// <summary>A customer is at the door of a mall or of the night market. The answer is <see cref="ResidentLife.StayAtMall"/> or <see cref="ResidentLife.LeaveMall"/>, given at once.</summary>
/// <param name="Mall">-1 when it was demolished while they were on their way.</param>
public sealed record ReachedMall(int Resident, int Mall, ShopMode By) : ResidentEvent;

/// <summary>A customer never got to the mall or the night market and is back home, or on the way there.</summary>
public sealed record MissedMall(int Resident, int Mall, ShopMode By) : ResidentEvent;

/// <summary>Somebody at home would like to go to this park now. The answer is <see cref="ResidentLife.GoToPark"/>, given at once.</summary>
public sealed record WantsToVisit(int Resident, int Home, int Park, bool CarFree) : ResidentEvent;

/// <summary>A visitor is at the gate. The answer is <see cref="ResidentLife.StayAtPark"/> or <see cref="ResidentLife.LeavePark"/>, given at once.</summary>
/// <param name="Park">-1 when it was demolished while they were on their way.</param>
public sealed record ReachedPark(int Resident, int Park) : ResidentEvent;

/// <summary>Somebody who was let into a park is on the way out, or gone for good: their place is free.</summary>
public sealed record LeftPark(int Park) : ResidentEvent;

/// <summary>Somebody lives here no more, or no longer comes in from outside.</summary>
/// <param name="Token">Who it was; see <see cref="Residents.Token"/>.</param>
public sealed record LeftCity(int Token) : ResidentEvent;

/// <summary>How somebody's trip to work ended, told before anything comes of it: after too many bad ones they give the job up.</summary>
/// <param name="Home">A building's number, or <see cref="Residents.Outside"/>; so is <paramref name="Job"/>.</param>
/// <param name="Bad">It failed or took too long to count as having come.</param>
public sealed record WentToWork(int Resident, int Home, int Job, ShopMode Way, bool Bad) : ResidentEvent;

/// <summary>A trip to work is over, whether or not it got there in time.</summary>
/// <param name="Minutes">Game minutes it took, <see cref="Shared.CommuteFailMinutes"/> at most.</param>
public sealed record Commuted(int Job, float Minutes) : ResidentEvent;
