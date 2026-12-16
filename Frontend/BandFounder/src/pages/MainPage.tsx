import ListingsListPublic from "../components/listing/listingPublic/listingsListPublic";
import ListingsFilters from "../components/listing/listingPublic/ListingsFilters";
import {useListingsFeed} from "../components/listing/listingPublic/useListingsFeed";
import ListingTemplate from "../components/listing/listingTemplate/listingTemplate";
import './styles/mainContainer.css'

export function MainPage() {
    const {
        listings,
        loading: listingsLoading,
        filters,
        lastListingElementRef,
        handleApplyFilters,
        handleResetFilters,
        refetchListings,
    } = useListingsFeed();

    return (
        <div id="mainContainer">
            <div className="feed-layout">
                <aside className="feed-sidebar">
                    <ListingsFilters
                        filters={filters}
                        onApply={handleApplyFilters}
                        onReset={handleResetFilters}
                    />
                </aside>
                <div className="feed-create">
                    <ListingTemplate onListingCreated={refetchListings}/>
                </div>
                <main className="feed-main">
                    <ListingsListPublic
                        listings={listings}
                        loading={listingsLoading}
                        lastListingElementRef={lastListingElementRef}
                    />
                </main>
            </div>
        </div>
    );
}
