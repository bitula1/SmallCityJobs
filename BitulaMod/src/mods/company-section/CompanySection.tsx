import { bindValue, useValue } from "cs2/api";
import { getModule } from "cs2/modding";
import "./CompanySection.css";

import {
    Children,
    cloneElement,
    isValidElement
} from "react";

const resourceAmount$ = bindValue<number>(
    "BitulaMod",
    "resourceAmount",
    -1
);

const availabilityAmount$ = bindValue<number>(
    "BitulaMod",
    "availabilityAmount",
    -1
);

const maxAvailabilityAmount$ = bindValue<number>(
    "BitulaMod",
    "maxAvailabilityAmount",
    -1
);

const InfoRow: any = getModule(
    "game-ui/game/components/selected-info-panel/shared-components/info-row/info-row.tsx",
    "InfoRow"
);

const LocalizedNumber: any = getModule(
    "game-ui/common/localization/localized-number.tsx",
    "LocalizedNumber"
);

const Tooltip: any = getModule(
    "game-ui/common/tooltip/tooltip.tsx",
    "Tooltip"
);

const outputResource$ = bindValue<string>(
    "BitulaMod",
    "outputResource",
    ""
);

export const CompanySection = (
    componentList: any): any => {
    const COMPANY_SECTION =
        "Game.UI.InGame.CompanySection";

    const VanillaCompanySection =
        componentList[COMPANY_SECTION];

    if (!VanillaCompanySection) {
        console.log(
            "BitulaMod: vanilla CompanySection not found"
        );

        return componentList;
    }

    componentList[COMPANY_SECTION] = (props: any) => {
        const resourceAmount = useValue(resourceAmount$);
        const availabilityAmount = useValue(availabilityAmount$);
        const outputResource = useValue(outputResource$);
        const maxAvailabilityAmount = useValue(maxAvailabilityAmount$);
        const availabilityPercent =
            availabilityAmount >= 0 && maxAvailabilityAmount > 0
                ? Math.round(1000 * availabilityAmount / maxAvailabilityAmount) / 10
                : -1;

        const vanillaSection =
            VanillaCompanySection(props);

        if (!isValidElement(vanillaSection)) {
            return vanillaSection;
        }

        const vanillaElement: any = vanillaSection;

        const rows: any[] = Children.toArray(
            vanillaElement.props.children
        );

        if (rows.length < 2) {
            return vanillaSection;
        }

        const newRows: any[] = [];

        if (resourceAmount >= 0) {
            newRows.push(
                <InfoRow
                    key="resource-amount"
                    left="Resource Amount"
                    right={
                        <>
                            <LocalizedNumber value={resourceAmount} />
                            {outputResource && (
                                <img
                                    src={`Media/Game/Resources/${outputResource}.svg`}
                                    className="resourceIcon"
                                />
                            )}
                        </>
                    }
                    tooltipKeys={props.tooltipKeys}
                    tooltipTags={props.tooltipTags}
                    disableFocus={true}
                    subRow={true}
                    uppercase={false}
                />
            );
        }

        if (availabilityPercent >= 0) {
            newRows.push(
                <InfoRow
                    key="availability-amount"
                    left="Service Availability"
                    right={
                        <Tooltip
                            tooltip={`${availabilityAmount} / ${maxAvailabilityAmount}`}
                        >
                            <span>{availabilityPercent}%</span>
                        </Tooltip>
                    }
                    tooltipKeys={props.tooltipKeys}
                    tooltipTags={props.tooltipTags}
                    disableFocus={true}
                    subRow={true}
                    uppercase={false}
                />
            );
        }

        // Insert after the Requires row.
        rows.splice(2, 0, ...newRows);

        return cloneElement(
            vanillaElement,
            {},
            ...rows
        );
    };

    return componentList;
};