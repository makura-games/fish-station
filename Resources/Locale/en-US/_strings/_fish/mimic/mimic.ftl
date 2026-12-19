roles-antag-mimic-name = Mimic
roles-antag-mimic-objective = Ambush unsuspecting crew members, devour corpses, and spread your kind.

ghost-role-information-mimic-name = Mimic
ghost-role-information-mimic-description = Ambush crew members who try to use you! Bite to drain stamina and devour corpses to heal.

ghost-role-information-mimic-prime-name = Prime Mimic
ghost-role-information-mimic-prime-description = An apex mimic! Disguise yourself as station objects, pounce on unsuspecting prey, devour corpses, and convert nearby objects into lesser mimics.

mimic-disguise-invalid-target = You cannot copy the appearance of that object!
mimic-disguise-success = You disguise yourself as { $target }.
mimic-reproduce-limit-reached = You cannot create any more mimics!
mimic-reproduce-no-targets = There are no suitable structures or storages nearby to convert.
mimic-reproduce-success = You convert { $target } into a mimic!

ent-FishMobMimicFish = mimic
    .desc = Surprise.
    .suffix = Fish

ent-FishMobMimicPrimeFish = prime mimic
    .desc = Surprise.
    .suffix = Fish

ent-FishMindRoleGhostRoleMimicFish = mimic role
    .desc = { ent-BaseMindRoleAntag.desc }
    .suffix = Fish

ent-FishActionMimicJumpFish = pounce
    .desc = Leap toward a target location, knocking down and biting the first creature you hit.
    .suffix = Fish

ent-FishActionMimicJumpWeakFish = weak pounce
    .desc = Leap a short distance toward a target location, knocking down and biting the first creature you hit.
    .suffix = Fish

ent-FishActionMimicDisguiseFish = copy appearance
    .desc = Disguise yourself as a nearby structure, storage, or vending machine.
    .suffix = Fish

ent-FishActionMimicReproduceFish = reproduce
    .desc = Convert a random nearby structure or storage into a lesser mimic.
    .suffix = Fish
